using System.Globalization;
using System.Xml.Linq;
using Surl.Protocol.Abstractions;

namespace Surl.Extended.Protocol.Xmpp;

/// <summary>
/// The rosters and offline messages of one XMPP server instance's accounts (ADR-0204): what a test seeds, what the
/// server serves on a roster request and delivers when the account becomes available, and what a live message to an
/// account that is away leaves behind. One per server, never static, safe for use from every connection's task.
/// </summary>
/// <remarks>
/// An account exists in the book once a roster item or an offline message has been added for it; a live message to
/// the bare JID of such an account that has no available stream is held for it (RFC 6121 8.5.2.2.2 allows it),
/// while one to any other account is answered <c>service-unavailable</c> as it always was. Held messages are
/// delivered, oldest first and each with a XEP-0203 delay, when a stream of the account sends available presence of
/// non-negative priority (XEP-0160 section 2), and are then gone.
/// </remarks>
/// <param name="timeProvider">The clock a held message's stamp is read from when none is given.</param>
public sealed class XmppAccountBook(TimeProvider timeProvider)
{
    /// <summary>The most accounts held at once.</summary>
    public const int MaxAccounts = 1000;

    /// <summary>The most roster items one account holds.</summary>
    public const int MaxRosterItemsPerAccount = 1000;

    /// <summary>The most offline messages one account holds; a live message past it is answered <c>service-unavailable</c>.</summary>
    public const int MaxOfflineMessagesPerAccount = 100;

    /// <summary>The most characters of a roster item's name, a group name, a subject or a body.</summary>
    public const int MaxTextLength = 65536;

    private const string DelayNamespace = "urn:xmpp:delay";

    private readonly Lock gate = new();
    private readonly Dictionary<string, Held> accounts = new(StringComparer.Ordinal);
    private int heldMessages;

    /// <summary>Where each change is published as a store change; nothing is published unless set.</summary>
    public ISurlEventPublisher Events { get; init; } = DiscardingSurlEventPublisher.Instance;

    /// <summary>The store the changes are published under, <c>xmpp</c> unless set.</summary>
    public StoreName StoreName { get; init; } = new("xmpp");

    /// <summary>
    /// Adds a contact to an account's roster, replacing the contact's earlier item (RFC 6121 2.1.2: a roster holds one
    /// item per contact JID).
    /// </summary>
    /// <param name="account">The account's bare JID, a localpart and a domain.</param>
    /// <param name="contact">The contact's bare JID.</param>
    /// <param name="name">The name to show for the contact, or <see langword="null"/>.</param>
    /// <param name="subscription"><c>none</c>, <c>to</c>, <c>from</c> or <c>both</c>; <c>none</c> (RFC 6121 2.1.2.5) when null.</param>
    /// <param name="groups">The groups the contact is in; none when null.</param>
    /// <returns>The item held.</returns>
    /// <exception cref="ArgumentException">An argument is one a roster cannot hold; the message says which.</exception>
    public XmppRosterItem AddRosterItem(string account, string contact, string? name, string? subscription, IReadOnlyList<string>? groups)
    {
        var accountJid = ReadAccount(account);
        var contactJid = XmppJid.Parse(contact);
        if (contactJid is null || contactJid.Resource is not null)
        {
            throw new ArgumentException("The contact must be a bare JID.", nameof(contact));
        }

        var held = ReadSubscription(subscription);
        CheckText(name, nameof(name), "name");
        var groupNames = (groups ?? []).ToList();
        foreach (var group in groupNames)
        {
            if (group.Length == 0)
            {
                throw new ArgumentException("A group name must not be empty.", nameof(groups));
            }

            CheckText(group, nameof(groups), "group name");
        }

        var key = accountJid.Bare.ToLowerInvariant();
        var item = new XmppRosterItem(contactJid.Bare.ToLowerInvariant(), string.IsNullOrEmpty(name) ? null : name, held, groupNames);
        lock (gate)
        {
            var roster = Account(key, nameof(account)).Roster;
            var at = roster.FindIndex(existing => existing.Contact == item.Contact);
            if (at < 0 && roster.Count >= MaxRosterItemsPerAccount)
            {
                throw new ArgumentException($"The account already holds {MaxRosterItemsPerAccount} roster items.", nameof(contact));
            }

            if (at < 0)
            {
                roster.Add(item);
            }
            else
            {
                roster[at] = item;
            }
        }

        Events.Publish(new StoreChangedEvent(StoreName, StoreChange.Seeded, $"{key} roster {item.Contact}", null, null));
        return item;
    }

    /// <summary>
    /// Holds a message for an account, as if it had been sent while no stream of the account was available.
    /// </summary>
    /// <param name="account">The account's bare JID.</param>
    /// <param name="from">The JID the message is from, bare or full.</param>
    /// <param name="body">The message text.</param>
    /// <param name="type"><c>chat</c> or <c>normal</c>; <c>chat</c> when null.</param>
    /// <param name="subject">The message subject, or <see langword="null"/>.</param>
    /// <param name="stamp">When it was held; the clock's now when null.</param>
    /// <returns>The message held.</returns>
    /// <exception cref="ArgumentException">An argument is one an offline message cannot hold; the message says which.</exception>
    public XmppOfflineMessage AddOfflineMessage(string account, string from, string body, string? type, string? subject, DateTimeOffset? stamp)
    {
        var accountJid = ReadAccount(account);
        if (XmppJid.Parse(from) is not { } fromJid)
        {
            throw new ArgumentException("The from must be a JID.", nameof(from));
        }

        var messageType = type ?? "chat";
        if (messageType is not ("chat" or "normal"))
        {
            throw new ArgumentException("The type must be chat or normal.", nameof(type));
        }

        CheckText(body, nameof(body), "body");
        CheckText(subject, nameof(subject), "subject");
        var client = XNamespace.Get(XmppNamespaces.Client);
        var message = new XElement(client + "message");
        message.SetAttributeValue("from", fromJid.Resource is null ? fromJid.Bare : $"{fromJid.Bare}/{fromJid.Resource}");
        message.SetAttributeValue("to", accountJid.Bare);
        message.SetAttributeValue("type", messageType);
        if (!string.IsNullOrEmpty(subject))
        {
            message.Add(new XElement(client + "subject", subject));
        }

        message.Add(new XElement(client + "body", body));
        return Hold(accountJid, message, stamp ?? timeProvider.GetUtcNow(), requireKnown: false, exchangeId: null, StoreChange.Seeded)
            ?? throw new ArgumentException($"The account already holds {MaxOfflineMessagesPerAccount} offline messages.", nameof(account));
    }

    /// <summary>
    /// Holds a live message for an account that has no available stream, when the account is in the book and has room.
    /// </summary>
    /// <param name="account">The account's bare JID.</param>
    /// <param name="message">The message as it is routed: <c>from</c> stamped, <c>to</c> the account.</param>
    /// <param name="exchangeId">The exchange the sender's stream is.</param>
    /// <returns><see langword="true"/> when the message was held.</returns>
    internal bool TryHold(XmppJid account, XElement message, long exchangeId) =>
        Hold(account, message, timeProvider.GetUtcNow(), requireKnown: true, exchangeId, StoreChange.Enqueued) is not null;

    /// <summary>
    /// The <c>jabber:iq:roster</c> query of an account (RFC 6121 2.1.3): its items in the order added, or an empty query.
    /// </summary>
    /// <param name="account">The account's bare JID.</param>
    /// <returns>The query's text.</returns>
    internal string RosterQuery(string account) => XmppRosterText.Query(RosterOf(account));

    /// <summary>
    /// Changes one item of an account's roster as a live exchange asked (RFC 6121 2.3 and 3), making the account when
    /// it is not in the book. An item keeps its place on the roster when it is replaced.
    /// </summary>
    /// <param name="account">The account's bare JID.</param>
    /// <param name="contact">The contact's bare JID.</param>
    /// <param name="change">Gets the item now held, or <see langword="null"/>, and returns the item to hold, or <see langword="null"/> for none.</param>
    /// <param name="exchangeId">The exchange the change is made for.</param>
    /// <returns>The item before and after; refused when the book is full.</returns>
    internal RosterChange ChangeRosterItem(string account, string contact, Func<XmppRosterItem?, XmppRosterItem?> change, long exchangeId)
    {
        var key = account.ToLowerInvariant();
        var contactKey = contact.ToLowerInvariant();
        XmppRosterItem? before;
        XmppRosterItem? after;
        lock (gate)
        {
            accounts.TryGetValue(key, out var held);
            var at = held?.Roster.FindIndex(existing => existing.Contact == contactKey) ?? -1;
            before = at < 0 ? null : held!.Roster[at];
            after = change(before);
            if (before is null && after is null)
            {
                return new RosterChange(null, null, false);
            }

            if (before is null && IsFullFor(held))
            {
                return new RosterChange(null, null, true);
            }

            held ??= accounts[key] = new Held([], []);
            StoreRosterItem(held.Roster, at, after);
        }

        Events.Publish(new StoreChangedEvent(StoreName, after is null ? StoreChange.Deleted : StoreChange.Written, $"{key} roster {contactKey}", null, exchangeId));
        return new RosterChange(before, after, false);
    }

    // Whether a new roster item has no room: the account is not in a full book, or its roster is full; the caller holds the gate.
    private bool IsFullFor(Held? held) =>
        held is null ? accounts.Count >= MaxAccounts : held.Roster.Count >= MaxRosterItemsPerAccount;

    private static void StoreRosterItem(List<XmppRosterItem> roster, int at, XmppRosterItem? item)
    {
        if (item is null)
        {
            roster.RemoveAt(at);
        }
        else if (at < 0)
        {
            roster.Add(item);
        }
        else
        {
            roster[at] = item;
        }
    }

    /// <summary>The items of an account's roster, in the order added; none for an account not in the book.</summary>
    /// <param name="account">The account's bare JID.</param>
    /// <returns>The items.</returns>
    public IReadOnlyList<XmppRosterItem> RosterOf(string account)
    {
        lock (gate)
        {
            return accounts.TryGetValue(account.ToLowerInvariant(), out var held) ? [.. held.Roster] : [];
        }
    }

    /// <summary>The offline messages of every account, oldest first within an account.</summary>
    /// <returns>The messages held.</returns>
    public IReadOnlyList<XmppOfflineMessage> OfflineMessages()
    {
        lock (gate)
        {
            return [.. accounts.Values.SelectMany(held => held.Offline)];
        }
    }

    /// <summary>The roster items of every account as (account, item) pairs, in the order the accounts and items were added.</summary>
    /// <returns>The items held.</returns>
    public IReadOnlyList<(string Account, XmppRosterItem Item)> RosterItems()
    {
        lock (gate)
        {
            return [.. accounts.SelectMany(pair => pair.Value.Roster.Select(item => (pair.Key, item)))];
        }
    }

    /// <summary>
    /// Takes the messages held for an account, oldest first, for delivery.
    /// </summary>
    /// <param name="account">The account's bare JID.</param>
    /// <param name="exchangeId">The exchange of the stream the messages are delivered to.</param>
    /// <returns>The messages, which the book no longer holds.</returns>
    internal IReadOnlyList<XmppOfflineMessage> TakeOffline(string account, long exchangeId)
    {
        var key = account.ToLowerInvariant();
        IReadOnlyList<XmppOfflineMessage> taken;
        lock (gate)
        {
            if (!accounts.TryGetValue(key, out var held) || held.Offline.Count == 0)
            {
                return [];
            }

            taken = [.. held.Offline];
            held.Offline.Clear();
        }

        foreach (var message in taken)
        {
            Events.Publish(new StoreChangedEvent(StoreName, StoreChange.Delivered, $"{key} {message.Id}", message.Stanza.Length, exchangeId));
        }

        return taken;
    }

    /// <summary>Forgets every account, its roster and its offline messages.</summary>
    public void Reset()
    {
        lock (gate)
        {
            accounts.Clear();
            heldMessages = 0;
        }
    }

    /// <summary>Takes what the book holds.</summary>
    /// <returns>The way to put it back, and the snapshot's size in bytes.</returns>
    public (Action Restore, long ByteCount) TakeSnapshot()
    {
        lock (gate)
        {
            var copy = accounts.ToDictionary(pair => pair.Key, pair => new Held([.. pair.Value.Roster], [.. pair.Value.Offline]), StringComparer.Ordinal);
            var messages = heldMessages;
            var bytes = accounts.Values.Sum(held => held.Roster.Sum(item => (long)item.Contact.Length) + held.Offline.Sum(message => (long)message.Stanza.Length));
            return (() => Restore(copy, messages), bytes);
        }
    }

    private void Restore(Dictionary<string, Held> copy, int messages)
    {
        lock (gate)
        {
            accounts.Clear();
            foreach (var (key, held) in copy)
            {
                accounts[key] = new Held([.. held.Roster], [.. held.Offline]);
            }

            heldMessages = messages;
        }
    }

    private XmppOfflineMessage? Hold(XmppJid account, XElement message, DateTimeOffset stamp, bool requireKnown, long? exchangeId, StoreChange change)
    {
        var key = account.Bare.ToLowerInvariant();
        var delayed = new XElement(message);
        delayed.Add(new XElement(
            XNamespace.Get(DelayNamespace) + "delay",
            new XAttribute("from", account.Domain),
            new XAttribute("stamp", stamp.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture))));
        var body = (string?)message.Element(XNamespace.Get(XmppNamespaces.Client) + "body") ?? string.Empty;
        XmppOfflineMessage offline;
        lock (gate)
        {
            if (requireKnown && !accounts.ContainsKey(key))
            {
                return null;
            }

            var held = Account(key, "account");
            if (held.Offline.Count >= MaxOfflineMessagesPerAccount)
            {
                return null;
            }

            offline = new XmppOfflineMessage(
                string.Create(CultureInfo.InvariantCulture, $"offline-{++heldMessages}"),
                key,
                (string?)message.Attribute("from") ?? string.Empty,
                (string?)message.Attribute("type") ?? "normal",
                body,
                stamp,
                delayed.ToString(SaveOptions.DisableFormatting));
            held.Offline.Add(offline);
        }

        Events.Publish(new StoreChangedEvent(StoreName, change, $"{key} {offline.Id}", offline.Stanza.Length, exchangeId));
        return offline;
    }

    // The account's entry, made when it is not there; the caller holds the gate.
    private Held Account(string key, string argumentName)
    {
        if (accounts.TryGetValue(key, out var held))
        {
            return held;
        }

        if (accounts.Count >= MaxAccounts)
        {
            throw new ArgumentException($"The book already holds {MaxAccounts} accounts.", argumentName);
        }

        return accounts[key] = new Held([], []);
    }

    private static XmppJid ReadAccount(string account) =>
        XmppJid.Parse(account) is { Localpart: not null, Resource: null } jid
            ? jid
            : throw new ArgumentException("The account must be a bare JID with a localpart, such as juliet@example.com.", nameof(account));

    private static string ReadSubscription(string? subscription) =>
        subscription is null or "none" or "to" or "from" or "both"
            ? subscription ?? "none"
            : throw new ArgumentException("The subscription must be none, to, from or both.", nameof(subscription));

    private static void CheckText(string? text, string argumentName, string what)
    {
        if (text is not null && text.Length > MaxTextLength)
        {
            throw new ArgumentException($"The {what} holds {text.Length} characters, more than the {MaxTextLength} the book holds.", argumentName);
        }
    }

    private sealed record Held(List<XmppRosterItem> Roster, List<XmppOfflineMessage> Offline);
}
