using System.Globalization;
using Surl.Core;
using Surl.Extended.Protocol.Xmpp;
using Surl.Protocol.Abstractions;

namespace Surl.Composition.Stores;

/// <summary>
/// Joins the XMPP rosters and offline messages to whole-instance reset, snapshot and restore and describes their
/// operations as data (ADR-0204): the <c>xmpp</c> store, held by an instance that serves <c>xmpp</c> or <c>xmpps</c>. Its
/// seeds <c>add_roster_item</c> and <c>add_offline_message</c> reach every host through the generic store operations
/// (<c>--seed</c>, <c>Surl.Api</c>'s store operations, the control endpoint and <c>surl-mcp</c>); its lists give the
/// roster items and the offline messages back, which includes the messages live clients sent to an account that was away.
/// </summary>
public static class XmppAccountStoreRegistration
{
    /// <summary>The store's name, <c>xmpp</c>.</summary>
    public static StoreName Name { get; } = new("xmpp");

    /// <summary>
    /// Describes the operations of <paramref name="book"/>: <c>add_roster_item</c> and <c>add_offline_message</c> (seed),
    /// <c>list_roster_items</c> and <c>list_offline_messages</c>.
    /// </summary>
    /// <param name="book">The accounts' rosters and offline messages the operations run against.</param>
    /// <returns>The operations.</returns>
    public static IReadOnlyList<StoreOperation> Operations(XmppAccountBook book) =>
    [
        new(
            "add_roster_item",
            StoreOperationKind.Seed,
            "Adds a contact to an account's roster, which the account is served when it asks for its roster (RFC 6121 2.1.3); a contact already on the roster is replaced.",
            [
                new StoreArgument("account", StoreArgumentType.Text, true, "The account's bare JID, such as juliet@example.com."),
                new StoreArgument("contact", StoreArgumentType.Text, true, "The contact's bare JID."),
                new StoreArgument("name", StoreArgumentType.Text, false, "The name to show for the contact."),
                new StoreArgument("subscription", StoreArgumentType.Text, false, "none, to, from or both; none when not given."),
                new StoreArgument("groups", StoreArgumentType.Text, false, "The groups the contact is in, one per line."),
            ],
            (values, _, cancellationToken) => RefuseOrRun(cancellationToken, () => book.AddRosterItem(
                values.Text("account")!,
                values.Text("contact")!,
                values.Text("name"),
                values.Text("subscription"),
                SplitLines(values.Text("groups"))))),
        new(
            "add_offline_message",
            StoreOperationKind.Seed,
            "Holds a message for an account as if it had been sent while the account had no available stream; it is delivered with a delay stamp when a stream of the account sends available presence (XEP-0160).",
            [
                new StoreArgument("account", StoreArgumentType.Text, true, "The account's bare JID."),
                new StoreArgument("from", StoreArgumentType.Text, true, "The JID the message is from."),
                new StoreArgument("body", StoreArgumentType.Text, true, "The message text."),
                new StoreArgument("type", StoreArgumentType.Text, false, "chat or normal; chat when not given."),
                new StoreArgument("subject", StoreArgumentType.Text, false, "The message subject."),
                new StoreArgument("stamp", StoreArgumentType.Text, false, "When the message was held, as an ISO 8601 date and time; the instance's clock when not given."),
            ],
            (values, _, cancellationToken) => RefuseOrRun(cancellationToken, () => book.AddOfflineMessage(
                values.Text("account")!,
                values.Text("from")!,
                values.Text("body")!,
                values.Text("type"),
                values.Text("subject"),
                ReadStamp(values.Text("stamp"))))),
        new(
            "list_roster_items",
            StoreOperationKind.List,
            "Lists the roster items of every account, in the order added.",
            [],
            (_, writer, _) => WriteRosterItems(book.RosterItems(), writer)),
        new(
            "list_offline_messages",
            StoreOperationKind.List,
            "Lists the messages held for accounts that were away, oldest first: those seeded and those live clients sent, until they are delivered.",
            [],
            (_, writer, _) => WriteOfflineMessages(book.OfflineMessages(), writer)),
    ];

    /// <summary>
    /// Builds the store that resets, snapshots and restores <paramref name="book"/>.
    /// </summary>
    /// <param name="book">The book the composed XMPP servers serve.</param>
    /// <param name="events">Where reset and restore are published.</param>
    /// <returns>The store, which also describes the operations.</returns>
    public static DelegateStoreAdapter For(XmppAccountBook book, SurlEventStream events) =>
        new(
            Name,
            _ =>
            {
                book.Reset();
                events.Publish(new StoreChangedEvent(Name, StoreChange.Reset, string.Empty, null, null));
                return Task.CompletedTask;
            },
            (_, _) =>
            {
                var (restore, byteCount) = book.TakeSnapshot();
                return Task.FromResult(new TakenSnapshot(
                    Name,
                    byteCount,
                    _ =>
                    {
                        restore();
                        events.Publish(new StoreChangedEvent(Name, StoreChange.Restored, string.Empty, null, null));
                        return Task.CompletedTask;
                    }));
            })
        {
            Operations = Operations(book),
            Subject = book,
        };

    // An argument the book cannot hold is the store's own refusal, in the book's text.
    private static Task RefuseOrRun(CancellationToken cancellationToken, Action add)
    {
        cancellationToken.ThrowIfCancellationRequested();
        try
        {
            add();
            return Task.CompletedTask;
        }
        catch (ArgumentException refusal)
        {
            throw new StoreOperationRefusedException(refusal.Message);
        }
    }

    private static List<string>? SplitLines(string? text) =>
        text?.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).ToList();

    private static DateTimeOffset? ReadStamp(string? text)
    {
        if (text is null)
        {
            return null;
        }

        return DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var stamp)
            ? stamp
            : throw new ArgumentException("The stamp must be an ISO 8601 date and time, such as 2026-12-01T09:30:00Z.", nameof(text));
    }

    private static Task WriteRosterItems(IReadOnlyList<(string Account, XmppRosterItem Item)> items, IStoreResultWriter writer)
    {
        writer.BeginList("roster_items");
        foreach (var (account, item) in items)
        {
            writer.BeginItem();
            writer.Text("account", account);
            writer.Text("contact", item.Contact);
            writer.Text("name", item.Name);
            writer.Text("subscription", item.Subscription);
            writer.Text("groups", string.Join('\n', item.Groups));
            writer.EndItem();
        }

        writer.EndList();
        return Task.CompletedTask;
    }

    private static Task WriteOfflineMessages(IReadOnlyList<XmppOfflineMessage> messages, IStoreResultWriter writer)
    {
        writer.BeginList("offline_messages");
        foreach (var message in messages)
        {
            writer.BeginItem();
            writer.Text("id", message.Id);
            writer.Text("account", message.Account);
            writer.Text("from", message.From);
            writer.Text("type", message.Type);
            writer.Text("body", message.Body);
            writer.Text("stamp", message.Stamp.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture));
            writer.EndItem();
        }

        writer.EndList();
        return Task.CompletedTask;
    }
}
