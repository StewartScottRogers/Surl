namespace Surl.Protocol.Abstractions;

/// <summary>
/// What a <see cref="StoreChangedEvent"/> says happened to its store.
/// </summary>
public enum StoreChange
{
    /// <summary>
    /// A file or object was written.
    /// </summary>
    Written,

    /// <summary>
    /// A file, folder, object, message or mailbox was deleted, or a session ended (ADR-0200 Amendment 2026-12-10).
    /// </summary>
    Deleted,

    /// <summary>
    /// A mail message was delivered to a mailbox.
    /// </summary>
    Delivered,

    /// <summary>
    /// A message was published to a topic.
    /// </summary>
    Published,

    /// <summary>
    /// A message was put on a queue.
    /// </summary>
    Enqueued,

    /// <summary>
    /// A delivered message was acknowledged.
    /// </summary>
    Acknowledged,

    /// <summary>
    /// An account was added.
    /// </summary>
    AccountAdded,

    /// <summary>
    /// An account was removed.
    /// </summary>
    AccountRemoved,

    /// <summary>
    /// A test seeded the store through the path a protocol uses.
    /// </summary>
    Seeded,

    /// <summary>
    /// The store was returned to its configured state.
    /// </summary>
    Reset,

    /// <summary>
    /// The store's contents were replaced with a snapshot's.
    /// </summary>
    Restored,

    /// <summary>
    /// A file, folder or mailbox was renamed, in one step: <see cref="StoreChangedEvent.Name"/> is
    /// its new name and <see cref="StoreChangedEvent.PreviousName"/> its old one.
    /// </summary>
    Renamed,

    /// <summary>
    /// A folder or mailbox was created, or a session, token or producer id came into being (ADR-0200 Amendment 2026-12-10).
    /// </summary>
    Created,

    /// <summary>
    /// The metadata an upload set for an object (its header fields, user metadata and ETag) was stored.
    /// </summary>
    MetadataStored,

    /// <summary>
    /// An offset was committed for a consumer group (ADR-0145 decision 10): one event for each partition a commit
    /// stores, named <c>$group/&lt;group id, % and / percent-encoded&gt;/&lt;canonical topic&gt;</c>.
    /// </summary>
    Committed,

    /// <summary>
    /// A binding was added to an exchange (ADR-0166): <see cref="StoreChangedEvent.Name"/> is <c>&lt;source&gt;/&lt;destination&gt;/&lt;routing key&gt;</c>.
    /// </summary>
    Bound,

    /// <summary>
    /// A binding was removed from an exchange, alone or because its exchange was deleted (ADR-0166).
    /// </summary>
    Unbound,

    /// <summary>
    /// A test marked a file read-only (ADR-0198 decision 6).
    /// </summary>
    MadeReadOnly,

    /// <summary>
    /// A test made a file writable again (ADR-0198 decision 6).
    /// </summary>
    MadeWritable,

    /// <summary>
    /// The owner or group ID recorded for a file or folder was set (ADR-0241 decision 2).
    /// </summary>
    OwnerChanged,

    /// <summary>
    /// A link was made in the content store (ADR-0242 decision 9).
    /// </summary>
    LinkCreated,
}
