using System.Xml;
using System.Xml.Linq;
using Surl.Core;
using Surl.Protocol.Abstractions;
using Surl.WebDav;

namespace Surl.Composition.Stores;

/// <summary>
/// Joins WebDAV's dead properties and locks to whole-instance reset, snapshot and restore and describes their operations as data
/// (ADR-0213 decision 6): the <c>webdav</c> store, held by an instance that was given <c>--webdav</c>. Its operations reach every
/// host through the generic store operations (<c>--seed 'webdav:set_property;path=/a.txt;namespace=urn:t;name=tag;value=x'</c>).
/// No event and no snapshot field of it carries a property value; no event carries a lock token (a listing does, so a stuck lock can
/// be released).
/// </summary>
public static class WebDavStoreRegistration
{
    /// <summary>The store's name, <c>webdav</c>.</summary>
    public static StoreName Name { get; } = new("webdav");

    /// <summary>
    /// Describes the operations of <paramref name="state"/>: <c>set_property</c>, <c>release_lock</c> and <c>clear</c> (seed),
    /// <c>list_properties</c> and <c>list_locks</c> (list). Each applies what the content store's other protocols did first.
    /// </summary>
    /// <param name="state">The state the operations run against.</param>
    /// <param name="follower">What applies the content changes other protocols made.</param>
    /// <returns>The operations.</returns>
    public static IReadOnlyList<StoreOperation> Operations(WebDavState state, WebDavContentFollower follower) =>
    [
        new(
            "set_property",
            StoreOperationKind.Seed,
            "Sets a dead property on a path, as a PROPPATCH would, so a test can seed one before it starts; the path need not exist yet.",
            [
                new StoreArgument("path", StoreArgumentType.Text, true, "The resource path as a person writes it, beginning with a slash, such as /docs/a.txt."),
                new StoreArgument("namespace", StoreArgumentType.Text, true, "The property's XML namespace, such as urn:test; not DAV:, whose properties a server alone owns."),
                new StoreArgument("name", StoreArgumentType.Text, true, "The property's local name, an XML name without a colon."),
                new StoreArgument("value", StoreArgumentType.Text, false, "The property's text value, at most 8192 bytes with its element; empty when not given."),
            ],
            (values, _, cancellationToken) => RefuseOrRun(cancellationToken, follower, () => SetProperty(state, values))),
        new(
            "list_properties",
            StoreOperationKind.List,
            "Lists the dead properties of a path, in the order they were set.",
            [new StoreArgument("path", StoreArgumentType.Text, true, "The resource path, beginning with a slash.")],
            (values, writer, cancellationToken) => RefuseOrRun(cancellationToken, follower, () => WriteProperties(state.PropertiesOf(WebDavState.KeyOfPath(values.Text("path")!)), writer))),
        new(
            "list_locks",
            StoreOperationKind.List,
            "Lists the live write locks with the token each is released by, the path, exclusive and deep flags, the account and the seconds left.",
            [],
            (_, writer, cancellationToken) => RefuseOrRun(cancellationToken, follower, () => WriteLocks(state.Locks, writer))),
        new(
            "release_lock",
            StoreOperationKind.Seed,
            "Releases a lock by its token whoever made it, so a stuck lock does not wait for its timeout.",
            [new StoreArgument("token", StoreArgumentType.Text, true, "The lock token, as list_locks gives it.")],
            (values, _, cancellationToken) => RefuseOrRun(cancellationToken, follower, () => ReleaseLock(state, values))),
        new(
            "clear",
            StoreOperationKind.Seed,
            "Drops every dead property and every lock, as deleting the whole tree would; each dropped path is published as deleted.",
            [],
            (_, _, cancellationToken) => RefuseOrRun(cancellationToken, follower, () => state.DropTree("/"))),
    ];

    /// <summary>
    /// Builds the store that resets, snapshots and restores <paramref name="state"/> and publishes every change to it on
    /// <paramref name="events"/>. It comes after the content store, whose changes <paramref name="follower"/> applies.
    /// </summary>
    /// <param name="state">The instance's WebDAV state.</param>
    /// <param name="events">Where the store's changes are published.</param>
    /// <param name="follower">What applies the content store's deletions and renames to <paramref name="state"/>.</param>
    /// <returns>The store, which also describes the operations.</returns>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    public static DelegateStoreAdapter For(WebDavState state, SurlEventStream events, WebDavContentFollower follower)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(events);
        ArgumentNullException.ThrowIfNull(follower);
        state.Changed += change => events.Publish(new StoreChangedEvent(Name, ChangeOf(change.Kind), Uri.UnescapeDataString(change.Path), null, null));
        return new DelegateStoreAdapter(
            Name,
            _ =>
            {
                follower.Drain();
                state.Reset();
                events.Publish(new StoreChangedEvent(Name, StoreChange.Reset, string.Empty, null, null));
                return Task.CompletedTask;
            },
            (_, _) =>
            {
                follower.Drain();
                var taken = state.Snapshot();
                return Task.FromResult(new TakenSnapshot(
                    Name,
                    CountBytes(taken),
                    _ =>
                    {
                        state.Restore(taken);
                        events.Publish(new StoreChangedEvent(Name, StoreChange.Restored, string.Empty, null, null));
                        return Task.CompletedTask;
                    }));
            })
        {
            Dependencies = [StoreName.Content],
            Operations = Operations(state, follower),
            Subject = state,
        };
    }

    private static StoreChange ChangeOf(WebDavChangeKind kind) =>
        kind switch
        {
            WebDavChangeKind.Written => StoreChange.Written,
            WebDavChangeKind.Seeded => StoreChange.Seeded,
            _ => StoreChange.Deleted,
        };

    // What the snapshot keeps alive, counted as the characters of each path, property element, token, owner and account it holds.
    private static long CountBytes(WebDavStateSnapshot snapshot) =>
        snapshot.DeadProperties.Sum(entry => (long)entry.Path.Length + entry.Element.Length)
        + (snapshot.Locks ?? []).Sum(held => (long)held.Token.Length + held.Key.Length + (held.OwnerXml?.Length ?? 0) + (held.Account?.Length ?? 0));

    private static void SetProperty(WebDavState state, StoreArgumentValues values)
    {
        var path = values.Text("path")!;
        var space = values.Text("namespace")!;
        if (!path.StartsWith('/'))
        {
            throw new ArgumentException("The path must begin with a slash.");
        }

        if (space.Length == 0 || space == WebDavNamespace)
        {
            throw new ArgumentException("The namespace must be given and must not be DAV:, whose properties a server alone owns.");
        }

        var property = new XElement(XNamespace.Get(space) + LocalNameOf(values.Text("name")!), values.Text("value") ?? string.Empty);
        if (state.Apply(WebDavState.KeyOfPath(path), [new DeadPropertyInstruction(true, property)], seeded: true) >= 0)
        {
            throw new ArgumentException($"The property is over {WebDavState.MaxValueBytes} bytes or the state holds its limit of properties.");
        }
    }

    private const string WebDavNamespace = "DAV:";

    private static string LocalNameOf(string name)
    {
        try
        {
            return XmlConvert.VerifyNCName(name);
        }
        catch (XmlException)
        {
            throw new ArgumentException("The name must be an XML name without a colon.");
        }
    }

    private static void ReleaseLock(WebDavState state, StoreArgumentValues values)
    {
        if (!state.Locks.ReleaseByToken(values.Text("token")!))
        {
            throw new ArgumentException("There is no lock with that token.");
        }
    }

    // An argument the state cannot hold is the store's own refusal, in the text above, never with a value or token in it.
    private static Task RefuseOrRun(CancellationToken cancellationToken, WebDavContentFollower follower, Action run)
    {
        cancellationToken.ThrowIfCancellationRequested();
        follower.Drain();
        try
        {
            run();
            return Task.CompletedTask;
        }
        catch (ArgumentException refusal)
        {
            throw new StoreOperationRefusedException(refusal.Message);
        }
    }

    private static void WriteProperties(IReadOnlyList<XElement> properties, IStoreResultWriter writer)
    {
        writer.BeginList("properties");
        foreach (var property in properties)
        {
            writer.BeginItem();
            writer.Text("namespace", property.Name.NamespaceName);
            writer.Text("name", property.Name.LocalName);
            writer.Text("value", property.Value);
            writer.EndItem();
        }

        writer.EndList();
    }

    private static void WriteLocks(WebDavLockTable table, IStoreResultWriter writer)
    {
        var now = table.Now;
        writer.BeginList("locks");
        foreach (var held in table.All())
        {
            writer.BeginItem();
            writer.Text("token", held.Token);
            writer.Text("path", Uri.UnescapeDataString(held.Key));
            writer.Flag("exclusive", held.IsExclusive);
            writer.Flag("deep", held.IsDeep);
            writer.Text("account", held.Account);
            writer.Number("remaining_seconds", (long)(held.Expires - now).TotalSeconds);
            writer.EndItem();
        }

        writer.EndList();
    }
}
