using System.Xml.Linq;
using Surl.Protocol.Abstractions;

namespace Surl.Extended.Protocol.Xmpp;

/// <summary>
/// What a stream's roster and subscription stanzas do to the account book, and who is told (RFC 6121 sections 2 and 3).
/// A roster set adds, replaces or removes the stream's own item and every stream of the account that asked for its
/// roster is pushed the change (2.1.6, 2.3, 2.5); subscription presence moves the two accounts' items through the
/// states of 3.1 to 3.4 and is delivered to the streams of the account it is addressed to; undirected presence goes to
/// the contacts whose item says they may see it (4.2.2, 4.3.2).
/// </summary>
/// <remarks>
/// Not served: roster versioning (<c>ver</c>), the presence a server sends on the approval of a subscription (3.1.5),
/// the unavailable presence it sends on its cancellation (3.2.2), presence probes, and the delivery of a subscription
/// answer to an account with no available stream (a request is kept and delivered; an answer is not).
/// </remarks>
/// <param name="registry">The server's bound streams and its account book.</param>
/// <param name="context">The exchange: its identifier and log.</param>
internal sealed class XmppRosterRouting(XmppSessionRegistry registry, ExchangeContext context)
{
    private static readonly XName ItemName = XNamespace.Get(XmppStanzaText.Roster) + "item";

    private static readonly XName GroupName = XNamespace.Get(XmppStanzaText.Roster) + "group";

    private static readonly XNamespace Client = XmppNamespaces.Client;

    /// <summary>Why a roster set was refused: the stanza error condition and its type.</summary>
    /// <param name="Condition">The condition.</param>
    /// <param name="Type">The error type.</param>
    public sealed record Refusal(string Condition, string Type);

    /// <summary>
    /// Applies a roster set (RFC 6121 2.3.3) from a stream to its own account's roster.
    /// </summary>
    /// <param name="requester">The stream that sent it.</param>
    /// <param name="query">The <c>jabber:iq:roster</c> query.</param>
    /// <returns>The refusal, or <see langword="null"/> when the roster was changed and the result is due.</returns>
    public Refusal? Set(XmppBoundSession requester, XElement query)
    {
        if (query.Elements().ToList() is not [{ } item] || item.Name != ItemName || item.Attribute("jid") is null)
        {
            return new Refusal("bad-request", "modify");
        }

        if (XmppJid.Parse((string)item.Attribute("jid")!) is not { Resource: null } contact)
        {
            return new Refusal("jid-malformed", "modify");
        }

        return (string?)item.Attribute("subscription") == "remove" ? Remove(requester.BareJid, contact.Bare) : Replace(requester.BareJid, contact.Bare, item);
    }

    /// <summary>
    /// Applies one subscription stanza (RFC 6121 section 3) from one account to another.
    /// </summary>
    /// <param name="type"><c>subscribe</c>, <c>subscribed</c>, <c>unsubscribe</c> or <c>unsubscribed</c>.</param>
    /// <param name="from">The sender's bare JID.</param>
    /// <param name="to">The addressee's bare JID.</param>
    /// <param name="original">The stanza the client sent, whose children are kept, or <see langword="null"/> for one the server makes.</param>
    public void Subscription(string type, string from, string to, XElement? original)
    {
        if (type == "subscribe")
        {
            Apply(from, to, item => (item ?? NewItem(to)) with { PendingOut = true });
            Apply(to, from, item => (item ?? NewItem(from)) with { PendingIn = true });
            Forward(type, from, to, original);
        }
        else if (type == "subscribed")
        {
            Approve(from, to, original);
        }
        else if (type == "unsubscribe")
        {
            Apply(from, to, item => Edited(item, kept => kept with { Subscription = WithoutTo(kept.Subscription), PendingOut = false }));
            Apply(to, from, item => Edited(item, kept => kept with { Subscription = WithoutFrom(kept.Subscription), PendingIn = false }));
            Forward(type, from, to, original);
        }
        else
        {
            Apply(from, to, item => Edited(item, kept => kept with { Subscription = WithoutFrom(kept.Subscription), PendingIn = false }));
            Apply(to, from, item => Edited(item, kept => kept with { Subscription = WithoutTo(kept.Subscription), PendingOut = false }));
            Forward(type, from, to, original);
        }
    }

    /// <summary>Delivers a stream's undirected presence to the streams of the contacts allowed to see it (RFC 6121 4.2.2 and 4.5.2).</summary>
    /// <param name="session">The stream.</param>
    /// <param name="presence">The presence as it is routed.</param>
    public void Broadcast(XmppBoundSession session, string presence)
    {
        foreach (var contact in registry.Book.RosterOf(session.BareJid).Where(item => item.Subscription is "from" or "both"))
        {
            foreach (var stream in registry.PresentStreams(contact.Contact))
            {
                stream.Deliver(presence);
            }
        }
    }

    /// <summary>
    /// Brings a stream that has just become available up to date (RFC 6121 4.2.2 and 3.1.3): the subscription requests
    /// waiting for its account, and the presence of the contacts it is subscribed to.
    /// </summary>
    /// <param name="session">The stream.</param>
    public void Greet(XmppBoundSession session)
    {
        foreach (var item in registry.Book.RosterOf(session.BareJid))
        {
            if (item.PendingIn)
            {
                session.Deliver(Stanza("subscribe", item.Contact, session.BareJid, null));
            }

            if (item.Subscription is "to" or "both")
            {
                registry.PresentPresences(item.Contact).ToList().ForEach(session.Deliver);
            }
        }
    }

    private Refusal? Replace(string account, string contact, XElement item)
    {
        var groups = item.Elements(GroupName).Select(group => group.Value).Distinct(StringComparer.Ordinal).ToList();
        var name = (string?)item.Attribute("name");
        if (groups.Any(group => group.Length == 0) || groups.Append(name).Any(text => text?.Length > XmppAccountBook.MaxTextLength))
        {
            return new Refusal("not-acceptable", "modify");
        }

        var change = Apply(account, contact, before => (before ?? NewItem(contact)) with { Name = string.IsNullOrEmpty(name) ? null : name, Groups = groups });
        return change.Refused ? new Refusal("resource-constraint", "wait") : null;
    }

    // RFC 6121 2.5: the item goes, the contact's subscription to the account is cancelled, and so is the account's to the contact.
    private Refusal? Remove(string account, string contact)
    {
        if (Apply(account, contact, _ => null).Before is not { } removed)
        {
            return new Refusal("item-not-found", "cancel");
        }

        if (removed.Subscription is "to" or "both")
        {
            Subscription("unsubscribe", account, contact, null);
        }

        if (removed.Subscription is "from" or "both")
        {
            Subscription("unsubscribed", account, contact, null);
        }

        return null;
    }

    // RFC 6121 3.1.5: the approver's item must hold the request, else there is nothing to approve.
    private void Approve(string from, string to, XElement? original)
    {
        var approved = Apply(from, to, item => item is { PendingIn: true } ? item with { Subscription = WithFrom(item.Subscription), PendingIn = false } : item);
        if (approved.Before is not { PendingIn: true })
        {
            context.Log.Note($"A subscribed from {from} to {to} was dropped: {to} has no request waiting.");
            return;
        }

        Apply(to, from, item => GainedTo(item ?? NewItem(from)));
        Forward("subscribed", from, to, original);
    }

    private RosterChange Apply(string account, string contact, Func<XmppRosterItem?, XmppRosterItem?> change)
    {
        var result = registry.Book.ChangeRosterItem(account, contact, change, context.ExchangeId);
        var shown = result.After is null ? null : XmppRosterText.Item(result.After);
        if (shown != (result.Before is null ? null : XmppRosterText.Item(result.Before)))
        {
            Push(account, shown ?? XmppRosterText.Removed(contact));
        }

        return result;
    }

    // RFC 6121 2.1.6: every stream of the account that asked for its roster, the requester's too.
    private void Push(string account, string itemText)
    {
        foreach (var stream in registry.RosterInterested(account))
        {
            stream.Deliver(XmppRosterText.Push(registry.NextPushId(), stream.FullJid, itemText));
            context.Log.Note($"Pushed a roster change to {stream.FullJid}.");
        }
    }

    private void Forward(string type, string from, string to, XElement? original)
    {
        var text = Stanza(type, from, to, original);
        var streams = registry.PresentStreams(to);
        streams.ToList().ForEach(stream => stream.Deliver(text));
        context.Log.Note($"A {type} from {from} was delivered to {streams.Count} stream(s) of {to}.");
    }

    // RFC 6121 3.1.2: a subscription stanza is stamped with the bare JIDs of both accounts.
    private static string Stanza(string type, string from, string to, XElement? original)
    {
        var stanza = original is null ? new XElement(Client + "presence") : new XElement(original);
        stanza.SetAttributeValue("type", type);
        stanza.SetAttributeValue("from", from);
        stanza.SetAttributeValue("to", to);
        return stanza.ToString(SaveOptions.DisableFormatting);
    }

    private static XmppRosterItem GainedTo(XmppRosterItem item) => item with { Subscription = WithTo(item.Subscription), PendingOut = false };

    private static XmppRosterItem NewItem(string contact) => new(contact.ToLowerInvariant(), null, "none", []);

    // A contact that only asked to subscribe is not on the roster; once its request is gone it is not kept.
    private static XmppRosterItem? Edited(XmppRosterItem? before, Func<XmppRosterItem, XmppRosterItem> edit)
    {
        if (before is null)
        {
            return null;
        }

        var edited = edit(before);
        return XmppRosterText.Item(before) is null && !edited.PendingIn ? null : edited;
    }

    private static string WithFrom(string subscription) => subscription is "to" or "both" ? "both" : "from";

    private static string WithTo(string subscription) => subscription is "from" or "both" ? "both" : "to";

    private static string WithoutFrom(string subscription) => subscription is "to" or "both" ? "to" : "none";

    private static string WithoutTo(string subscription) => subscription is "from" or "both" ? "from" : "none";
}
