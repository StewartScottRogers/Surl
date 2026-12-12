namespace Surl.Protocol.Http;

/// <summary>
/// The resumable uploads in progress on one instance, by upload id (ADR-0221 decisions 4 and 5): each is a destination path,
/// a declared length and the bytes staged in memory so far, never in the served folder. A resumable upload is kept for
/// <see cref="Lifetime"/> after its last creation or append and then expires; expiry is judged against the clock a caller
/// passes in, so no timer or thread exists. Safe for use from many connections; holds no static state.
/// </summary>
/// <param name="lifetime">How long an upload may lie untouched before it expires; more than zero.</param>
/// <param name="stagedByteLimit">The most bytes staged across every upload; <see cref="MaxStagedBytes"/> unless a test wants less.</param>
public sealed class ResumableUploads(TimeSpan lifetime, long stagedByteLimit = ResumableUploads.MaxStagedBytes)
{
    /// <summary>The most uploads in progress at once.</summary>
    public const int MaxUploads = 64;

    /// <summary>The most bytes staged across every upload, unless a smaller limit is given.</summary>
    public const long MaxStagedBytes = 256L * 1024 * 1024;

    /// <summary>How long an upload lasts when nothing says otherwise: one hour.</summary>
    public static readonly TimeSpan DefaultLifetime = TimeSpan.FromHours(1);

    private readonly object gate = new();
    private readonly Dictionary<string, Entry> entries = new(StringComparer.Ordinal);

    /// <summary>The most bytes staged across every upload of this book.</summary>
    public long StagedByteLimit { get; } = stagedByteLimit;

    /// <summary>How long an upload may lie untouched before it expires.</summary>
    public TimeSpan Lifetime { get; } = lifetime > TimeSpan.Zero
        ? lifetime
        : throw new ArgumentOutOfRangeException(nameof(lifetime), "A resumable upload's lifetime is more than zero.");

    /// <summary>The ids of the uploads in progress, in the order they were made.</summary>
    public IReadOnlyList<string> Ids
    {
        get
        {
            lock (gate)
            {
                return [.. entries.Keys];
            }
        }
    }

    /// <summary>Drops every upload that has expired.</summary>
    /// <param name="now">The instant to judge by.</param>
    /// <returns>The ids dropped.</returns>
    public IReadOnlyList<string> RemoveExpired(DateTimeOffset now)
    {
        lock (gate)
        {
            var expired = entries.Values.Where(entry => entry.ExpiresAt <= now).Select(entry => entry.Id).ToList();
            expired.ForEach(id => entries.Remove(id));

            return expired;
        }
    }

    /// <summary>Starts an upload that has no bytes yet.</summary>
    /// <param name="id">The new upload's id, not in use.</param>
    /// <param name="destinationPath">The request path the finished file is stored at.</param>
    /// <param name="length">The declared length, 1 or more for tus; any length or <see cref="ResumableUploadState.UnknownLength"/> for the draft.</param>
    /// <param name="metadata">The tus <c>Upload-Metadata</c> value as sent, or <see langword="null"/>.</param>
    /// <param name="now">The instant the upload is made.</param>
    /// <param name="protocol">Which protocol made the upload; <see cref="ResumableUploadState.TusProtocol"/> unless given.</param>
    /// <returns>The upload as it stands, or <see langword="null"/> when <see cref="MaxUploads"/> are in progress.</returns>
    public ResumableUploadState? Create(string id, string destinationPath, long length, string? metadata, DateTimeOffset now, string protocol = ResumableUploadState.TusProtocol)
    {
        lock (gate)
        {
            if (entries.Count >= MaxUploads)
            {
                return null;
            }

            var entry = new Entry(id, destinationPath, length, metadata, now + Lifetime, protocol);
            entries.Add(id, entry);

            return entry.State();
        }
    }

    /// <summary>Looks an upload up.</summary>
    /// <param name="id">The upload's id.</param>
    /// <returns>The upload as it stands, or <see langword="null"/> when there is none.</returns>
    public ResumableUploadState? Find(string id)
    {
        lock (gate)
        {
            return entries.TryGetValue(id, out var entry) ? entry.State() : null;
        }
    }

    /// <summary>The most bytes an append to an upload may carry now: what its length leaves, and what the staging limit leaves.</summary>
    /// <param name="id">The upload's id.</param>
    /// <returns>The room in bytes, 0 when there is no such upload.</returns>
    public long RoomFor(string id)
    {
        lock (gate)
        {
            return entries.TryGetValue(id, out var entry)
                ? Math.Min(entry.RoomForLength(), StagedByteLimit - StagedByteCount())
                : 0;
        }
    }

    /// <summary>
    /// Appends bytes at an offset, atomically. When the append reaches the declared length the upload leaves the book and its
    /// bytes come back to be stored.
    /// </summary>
    /// <param name="id">The upload's id.</param>
    /// <param name="expectedOffset">The offset the client says the upload is at.</param>
    /// <param name="bytes">The bytes to append.</param>
    /// <param name="now">The instant of the append, from which the upload's expiry slides.</param>
    /// <param name="completion">How the request says whether it finishes the upload; by length unless the IETF draft says otherwise.</param>
    /// <returns>How it went.</returns>
    public ResumableAppendResult Append(string id, long expectedOffset, ReadOnlySpan<byte> bytes, DateTimeOffset now, ResumableCompletion completion = ResumableCompletion.ByLength)
    {
        lock (gate)
        {
            if (!entries.TryGetValue(id, out var entry))
            {
                return new ResumableAppendResult(ResumableAppendOutcome.Missing, null, null);
            }

            var state = entry.State();
            if (state.Offset != expectedOffset)
            {
                return new ResumableAppendResult(ResumableAppendOutcome.OffsetMismatch, state, null);
            }

            if (bytes.Length > entry.RoomForLength())
            {
                return new ResumableAppendResult(ResumableAppendOutcome.PastLength, state, null);
            }

            if (bytes.Length > StagedByteLimit - StagedByteCount())
            {
                return new ResumableAppendResult(ResumableAppendOutcome.NoRoom, state, null);
            }

            if (entry.ContradictsLength(bytes.Length, completion))
            {
                return new ResumableAppendResult(ResumableAppendOutcome.LengthMismatch, state, null);
            }

            entry.Staged.Write(bytes);
            entry.ExpiresAt = now + Lifetime;
            if (!entry.IsFinished(completion))
            {
                return new ResumableAppendResult(ResumableAppendOutcome.Appended, entry.State(), null);
            }

            entries.Remove(id);

            return new ResumableAppendResult(ResumableAppendOutcome.Completed, entry.State(), entry.Staged.ToArray());
        }
    }

    /// <summary>Drops an upload and its staged bytes.</summary>
    /// <param name="id">The upload's id.</param>
    /// <returns><see langword="true"/> when there was such an upload.</returns>
    public bool Remove(string id)
    {
        lock (gate)
        {
            return entries.Remove(id);
        }
    }

    private long StagedByteCount() => entries.Values.Sum(entry => entry.Staged.Length);

    /// <summary>Reads the bytes staged for an upload so far.</summary>
    /// <param name="id">The upload's id.</param>
    /// <returns>A copy of the staged bytes, or <see langword="null"/> when there is no such upload.</returns>
    public byte[]? ReadStaged(string id)
    {
        lock (gate)
        {
            return entries.TryGetValue(id, out var entry) ? entry.Staged.ToArray() : null;
        }
    }

    /// <summary>Takes every upload in progress with its staged bytes, in the order they were made.</summary>
    /// <returns>The uploads, copied: later appends do not change them.</returns>
    public IReadOnlyList<ResumableUploadSnapshot> Snapshot()
    {
        lock (gate)
        {
            return [.. entries.Values.Select(entry => new ResumableUploadSnapshot(entry.State(), entry.Staged.ToArray()))];
        }
    }

    /// <summary>Replaces every upload in progress with those of a snapshot, keeping each one's expiry instant.</summary>
    /// <param name="snapshot">What <see cref="Snapshot"/> returned.</param>
    public void Restore(IReadOnlyList<ResumableUploadSnapshot> snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        lock (gate)
        {
            entries.Clear();
            foreach (var kept in snapshot)
            {
                var state = kept.State;
                var entry = new Entry(state.Id, state.DestinationPath, state.Length, state.Metadata, state.ExpiresAt, state.Protocol);
                entry.Staged.Write(kept.StagedBytes);
                entries.Add(state.Id, entry);
            }
        }
    }

    /// <summary>Drops every upload and its staged bytes.</summary>
    /// <returns>The ids dropped.</returns>
    public IReadOnlyList<string> Clear()
    {
        lock (gate)
        {
            var dropped = entries.Keys.ToList();
            entries.Clear();

            return dropped;
        }
    }

    private sealed class Entry(string id, string destinationPath, long length, string? metadata, DateTimeOffset expiresAt, string protocol)
    {
        public string Id { get; } = id;

        public long Length { get; } = length;

        public MemoryStream Staged { get; } = new();

        public DateTimeOffset ExpiresAt { get; set; } = expiresAt;

        public bool IsKnownLength => Length != ResumableUploadState.UnknownLength;

        public long RoomForLength() => IsKnownLength ? Length - Staged.Length : long.MaxValue;

        // A draft request that says "complete" must land on the declared length, and one that says "not complete" must not.
        public bool ContradictsLength(int appendedByteCount, ResumableCompletion completion) =>
            completion != ResumableCompletion.ByLength
            && IsKnownLength
            && (Staged.Length + appendedByteCount == Length) != (completion == ResumableCompletion.Complete);

        public bool IsFinished(ResumableCompletion completion) =>
            completion == ResumableCompletion.Complete || (completion == ResumableCompletion.ByLength && IsKnownLength && Staged.Length >= Length);

        public ResumableUploadState State() => new(Id, destinationPath, Length, Staged.Length, metadata, ExpiresAt, protocol);
    }
}
