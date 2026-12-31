using Surl.Protocol.Abstractions;

namespace Surl.Content;

/// <content>
/// Each entry's owner and group ID (ADR-0241 decision 2): a record of the store's own, both zero
/// until set, never an access check and never read from or written to the host.
/// </content>
public sealed partial class ContentStore
{
    /// <summary>
    /// The most entries whose owner or group is recorded; a record for one more is refused
    /// (ADR-0241 decision 2).
    /// </summary>
    public const int MaxOwnerRecords = 100_000;

    private const string HiddenShareNamesKeyPrefix = "/" + ServiceStateFolderName + "/" + HiddenShareNamesFolderName;

    // Only entries whose owner or group is not zero, by the request path that reaches them, under
    // the hidden share names' prefix for a caller who may not read the share (ADR-0194).
    private readonly Dictionary<string, Ownership> ownersByKey = new(StringComparer.Ordinal);
    private readonly Lock ownersGate = new();

    /// <summary>
    /// Sets the owner and group of the file or directory at a mapped location, for a peer that asked
    /// (an SFTP <c>SETSTAT</c> with <c>UIDGID</c>).
    /// </summary>
    /// <remarks>
    /// The record grants nothing: no login or share rule looks at it. A change publishes one
    /// <see cref="StoreChange.OwnerChanged"/> with the caller's exchange; setting what is already
    /// there publishes nothing. A read-only file allows it. A rename carries the record, a
    /// directory's with everything below it; a delete drops it; a write over the file keeps it.
    /// </remarks>
    /// <param name="mapping">A mapping this content store returned with
    /// <see cref="ContentPathMapping.IsMapped"/> set.</param>
    /// <param name="ownerId">The owner's ID.</param>
    /// <param name="groupId">The group's ID.</param>
    /// <returns><see cref="ContentChangeResult.Done"/>; <see cref="ContentChangeResult.Absent"/>
    /// when nothing is there, it is hidden, or it is a file asked for with a trailing <c>/</c>; or
    /// <see cref="ContentChangeResult.NotPermitted"/> when
    /// <see cref="ContentExposureOptions.AllowUploads"/> is off, the share is read-only or grants the
    /// caller only reading, or <see cref="MaxOwnerRecords"/> other entries are recorded.</returns>
    /// <exception cref="ArgumentException"><paramref name="mapping"/> is a refusal.</exception>
    public ContentChangeResult SetOwner(ContentPathMapping mapping, uint ownerId, uint groupId)
    {
        string location = RequireLocation(mapping);
        if (CurrentEntryKind(mapping, location) == ContentEntryKind.None)
        {
            return ContentChangeResult.Absent;
        }

        if (!PermitsWrites(mapping))
        {
            return ContentChangeResult.NotPermitted;
        }

        string name = OwnedNameOf(mapping.Container!, location);
        OwnerRecording recording = RecordOwner(OwnerKeyOf(mapping.Container!, name), new Ownership(ownerId, groupId));
        if (recording == OwnerRecording.Refused)
        {
            return ContentChangeResult.NotPermitted;
        }

        if (recording == OwnerRecording.Changed)
        {
            eventsAndFaults.PublishChange(StoreChange.OwnerChanged, name, null, exchangeId: mapping.Caller!.ExchangeId);
        }

        return ContentChangeResult.Done;
    }

    /// <summary>
    /// Sets the owner and group of a stored file or directory for a test (ADR-0241 decision 6), so
    /// its client has an owner to read. The test's own change: it needs neither
    /// <see cref="ContentExposureOptions.AllowUploads"/> nor write access to a share, never asks the
    /// fault plan, and works on a store on disk.
    /// </summary>
    /// <remarks>
    /// Each call that answers <see cref="ContentChangeResult.Done"/> publishes one
    /// <see cref="StoreChange.OwnerChanged"/> change with no exchange.
    /// </remarks>
    /// <param name="requestPath">The entry's path, as a request path.</param>
    /// <param name="ownerId">The owner's ID.</param>
    /// <param name="groupId">The group's ID.</param>
    /// <returns><see cref="ContentChangeResult.Done"/>; <see cref="ContentChangeResult.Absent"/>,
    /// changing and publishing nothing, when nothing is there; or
    /// <see cref="ContentChangeResult.NotPermitted"/> when <see cref="MaxOwnerRecords"/> other
    /// entries are recorded.</returns>
    /// <exception cref="ArgumentException"><paramref name="requestPath"/> is a path a request may not
    /// name.</exception>
    public ContentChangeResult SetOwnerForTheTest(string requestPath, uint ownerId, uint groupId)
    {
        ContentPathMapping mapping = MapForTheTest(requestPath);
        string location = mapping.Location!;
        if (CurrentEntryKind(mapping, location) == ContentEntryKind.None)
        {
            return ContentChangeResult.Absent;
        }

        string name = OwnedNameOf(mapping.Container!, location);
        if (RecordOwner(OwnerKeyOf(mapping.Container!, name), new Ownership(ownerId, groupId)) == OwnerRecording.Refused)
        {
            return ContentChangeResult.NotPermitted;
        }

        eventsAndFaults.PublishChange(StoreChange.OwnerChanged, name, null);
        return ContentChangeResult.Done;
    }

    // Zero and zero is what an entry never set has, so it is kept as no record.
    private OwnerRecording RecordOwner(string key, Ownership ownership)
    {
        lock (ownersGate)
        {
            bool isRecorded = ownersByKey.TryGetValue(key, out Ownership recorded);
            if (recorded == ownership)
            {
                return OwnerRecording.Unchanged;
            }

            if (ownership == default)
            {
                ownersByKey.Remove(key);
            }
            else if (!isRecorded && ownersByKey.Count >= MaxOwnerRecords)
            {
                return OwnerRecording.Refused;
            }
            else
            {
                ownersByKey[key] = ownership;
            }

            WriteOwnerRecords();
            return OwnerRecording.Changed;
        }
    }

    private Ownership OwnershipAt(ContentContainer container, string location)
    {
        lock (ownersGate)
        {
            // With nothing recorded, the file system is not asked to resolve the root again.
            return ownersByKey.Count == 0
                ? default
                : ownersByKey.GetValueOrDefault(OwnerKeyOf(container, OwnedNameOf(container, location)));
        }
    }

    private string OwnerKeyAt(ContentPathMapping mapping, string location) =>
        OwnerKeyOf(mapping.Container!, OwnedNameOf(mapping.Container!, location));

    private string OwnerKeyOf(ContentContainer container, string name) =>
        container == hiddenShareNames ? HiddenShareNamesKeyPrefix + name : name;

    // The request path that reaches the location, the root's own "/" and a share's root "/<share>".
    private static string OwnedNameOf(ContentContainer container, string location)
    {
        if (!IsSamePath(location, container.ResolvedRoot))
        {
            return PublishedNameOf(container, location);
        }

        return container.PublishedPrefix.Length == 0 ? "/" : container.PublishedPrefix;
    }

    // Drops the records at a deleted entry, and any left below it by a change made outside Surl.
    private void ForgetOwners(string key)
    {
        lock (ownersGate)
        {
            if (RemoveOwnersAtOrBelow(key))
            {
                WriteOwnerRecords();
            }
        }
    }

    private bool RemoveOwnersAtOrBelow(string key)
    {
        string[] removed = KeysAtOrBelow(key);
        foreach (string recorded in removed)
        {
            ownersByKey.Remove(recorded);
        }

        return removed.Length > 0;
    }

    // The records at and below the old name move to the new one, and those of a replaced target go.
    private void MoveOwners(string fromKey, string toKey)
    {
        lock (ownersGate)
        {
            KeyValuePair<string, Ownership>[] moving = [.. KeysAtOrBelow(fromKey).Select(key => KeyValuePair.Create(key, ownersByKey[key]))];
            bool replaced = RemoveOwnersAtOrBelow(toKey);
            RemoveOwnersAtOrBelow(fromKey);
            foreach ((string key, Ownership ownership) in moving)
            {
                ownersByKey[toKey + key[fromKey.Length..]] = ownership;
            }

            if (replaced || moving.Length > 0)
            {
                WriteOwnerRecords();
            }
        }
    }

    private string[] KeysAtOrBelow(string key) =>
        [.. ownersByKey.Keys.Where(recorded => recorded.StartsWith(key, StringComparison.Ordinal)
            && (recorded.Length == key.Length || recorded[key.Length] == '/'))];

    private Dictionary<string, Ownership> CaptureOwners()
    {
        lock (ownersGate)
        {
            return new Dictionary<string, Ownership>(ownersByKey, StringComparer.Ordinal);
        }
    }

    private void ReplaceOwners(IReadOnlyDictionary<string, Ownership> owners)
    {
        lock (ownersGate)
        {
            ownersByKey.Clear();
            foreach ((string key, Ownership ownership) in owners)
            {
                ownersByKey.Add(key, ownership);
            }

            WriteOwnerRecords();
        }
    }

    /// <summary>An entry's owner and group; the default, zero and zero, for one never set.</summary>
    internal readonly record struct Ownership(uint OwnerId, uint GroupId);

    private enum OwnerRecording
    {
        Unchanged,
        Changed,
        Refused,
    }
}
