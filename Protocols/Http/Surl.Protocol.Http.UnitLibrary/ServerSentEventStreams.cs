using System.Diagnostics.CodeAnalysis;

namespace Surl.Protocol.Http;

/// <summary>
/// The event streams of one instance, by request path (ADR-0220 decision 1). A stream is one named resource: the path has no
/// wildcard. Safe for use from many connections.
/// </summary>
public sealed class ServerSentEventStreams
{
    /// <summary>The most streams held at once.</summary>
    public const int MaxStreams = 64;

    /// <summary>The most readers an instance holds at once; a reader past it is answered <c>503</c>.</summary>
    public const int MaxReaders = 256;

    /// <summary>The most milliseconds <c>pace_ms</c> may be.</summary>
    public const int MaxPaceMilliseconds = 60_000;

    /// <summary>The fewest milliseconds a non-zero <c>keepalive_ms</c> may be.</summary>
    public const int MinKeepAliveMilliseconds = 100;

    /// <summary>The most milliseconds <c>keepalive_ms</c> may be.</summary>
    public const int MaxKeepAliveMilliseconds = 3_600_000;

    private readonly object gate = new();
    private int readerCount;
    private readonly Dictionary<string, ServerSentEventStream> streams = new(StringComparer.Ordinal);

    /// <summary>The streams held, in the order added.</summary>
    public IReadOnlyList<ServerSentEventStream> Streams
    {
        get
        {
            lock (gate)
            {
                return [.. streams.Values];
            }
        }
    }

    /// <summary>How many responses are reading a stream of this instance now.</summary>
    public int ReaderCount => Volatile.Read(ref readerCount);

    /// <summary>Adds a stream.</summary>
    /// <param name="path">The request path: it starts with <c>/</c> and holds no <c>*</c>, <c>?</c>, <c>#</c>, space or control character.</param>
    /// <param name="file">The events the stream starts with.</param>
    /// <param name="open">Whether a response stays open after the events held.</param>
    /// <param name="paceMilliseconds">How long a response waits between the events it replays, 0 to 60,000; 0 for no wait.</param>
    /// <param name="keepAliveMilliseconds">How long an open stream sits with nothing written before a keep-alive comment, 0 for none or 100 to 3,600,000.</param>
    /// <returns>The stream added.</returns>
    /// <exception cref="ArgumentException">The path is not one a stream can have, is held already, or the instance holds the most streams.</exception>
    /// <param name="retryMilliseconds">The <c>retry</c> written at the head of each response, 0 to 3,600,000; null takes the file's.</param>
    /// <param name="keepOnReset">Whether a reset keeps the stream, returned to its start state.</param>
    public ServerSentEventStream Add(
        string path, ServerSentEventFile file, bool open, int paceMilliseconds = 0, int keepAliveMilliseconds = 0, int? retryMilliseconds = null, bool keepOnReset = false)
    {
        if (retryMilliseconds is < 0 or > ServerSentEventFile.MaxRetryMilliseconds)
        {
            throw new ArgumentException($"The retry must be 0 to {ServerSentEventFile.MaxRetryMilliseconds} milliseconds.", nameof(retryMilliseconds));
        }

        ArgumentNullException.ThrowIfNull(path);
        ArgumentNullException.ThrowIfNull(file);
        if (!IsStreamPath(path))
        {
            throw new ArgumentException("The path must start with / and hold no *, ?, #, space or control character.", nameof(path));
        }

        if (paceMilliseconds is < 0 or > MaxPaceMilliseconds)
        {
            throw new ArgumentException($"The pace must be 0 to {MaxPaceMilliseconds} milliseconds.", nameof(paceMilliseconds));
        }

        if (keepAliveMilliseconds is not 0 and (< MinKeepAliveMilliseconds or > MaxKeepAliveMilliseconds))
        {
            throw new ArgumentException($"The keep-alive must be 0 or {MinKeepAliveMilliseconds} to {MaxKeepAliveMilliseconds} milliseconds.", nameof(keepAliveMilliseconds));
        }

        lock (gate)
        {
            if (streams.ContainsKey(path))
            {
                throw new ArgumentException("A stream is held at that path already.", nameof(path));
            }

            if (streams.Count >= MaxStreams)
            {
                throw new ArgumentException($"The instance already holds {MaxStreams} streams.", nameof(path));
            }

            var stream = new ServerSentEventStream(path, file, open, paceMilliseconds, keepAliveMilliseconds, retryMilliseconds, keepOnReset);
            streams.Add(path, stream);
            return stream;
        }
    }

    /// <summary>The most responses <see cref="Connections"/> keeps; the oldest are dropped past it.</summary>
    public const int MaxConnections = 1000;

    private readonly List<ServerSentEventConnection> connections = [];

    /// <summary>The responses begun for a stream, oldest first, the newest <see cref="MaxConnections"/>.</summary>
    public IReadOnlyList<ServerSentEventConnection> Connections
    {
        get
        {
            lock (gate)
            {
                return [.. connections];
            }
        }
    }

    /// <summary>Records a response that began for a stream, and counts it as a reader of the stream until it finishes.</summary>
    /// <param name="stream">The stream the response reads.</param>
    /// <param name="lastEventId">The request's <c>Last-Event-ID</c> as received, or null.</param>
    /// <param name="resume">How the response began.</param>
    /// <param name="firstEventIndex">The index of the first item the response sends.</param>
    /// <returns>The record, which the response updates as it writes.</returns>
    public ServerSentEventConnection BeginConnection(ServerSentEventStream stream, string? lastEventId, ServerSentEventResume resume, int firstEventIndex)
    {
        ArgumentNullException.ThrowIfNull(stream);
        var connection = new ServerSentEventConnection(stream, lastEventId, resume, firstEventIndex);
        lock (gate)
        {
            connections.Add(connection);
            if (connections.Count > MaxConnections)
            {
                connections.RemoveAt(0);
            }
        }

        return connection;
    }

    /// <summary>
    /// Returns every stream to its start state: a stream added without <c>keep_on_reset</c> is removed and one added with it goes
    /// back to the items it started with, not ended. Readers waiting are finished cleanly and the connections are forgotten.
    /// </summary>
    public void Reset()
    {
        lock (gate)
        {
            var held = streams.Values.ToList();
            streams.Clear();
            connections.Clear();
            foreach (var old in held)
            {
                old.End();
                if (old.KeepOnReset)
                {
                    streams.Add(old.Path, Rebuild(old, old.StartItems, wasEnded: false));
                }
            }
        }
    }

    /// <summary>Takes the streams as they are now, with the items added since they started.</summary>
    /// <returns>What puts the streams back, and the bytes of the items held.</returns>
    public (Action Restore, long ByteCount) TakeSnapshot()
    {
        List<(ServerSentEventStream Stream, IReadOnlyList<ServerSentEvent> Items, bool Ended)> taken;
        lock (gate)
        {
            taken = [.. streams.Values.Select(stream => { var (items, ended) = stream.TakeState(); return (stream, items, ended); })];
        }

        var byteCount = taken.Sum(held => held.Items.Sum(item => (long)item.ToBytes().Length));

        return (() => Restore(taken), byteCount);
    }

    private void Restore(List<(ServerSentEventStream Stream, IReadOnlyList<ServerSentEvent> Items, bool Ended)> taken)
    {
        lock (gate)
        {
            foreach (var old in streams.Values)
            {
                old.End();
            }

            streams.Clear();
            connections.Clear();
            foreach (var (stream, items, ended) in taken)
            {
                streams.Add(stream.Path, Rebuild(stream, items, ended));
            }
        }
    }

    // A stream of the same settings over the given items: a new object, so the readers of the old one are finished by its end.
    private static ServerSentEventStream Rebuild(ServerSentEventStream like, IReadOnlyList<ServerSentEvent> items, bool wasEnded)
    {
        var rebuilt = new ServerSentEventStream(
            like.Path, new ServerSentEventFile(like.StartItems, like.RetryMilliseconds), like.Open, like.PaceMilliseconds, like.KeepAliveMilliseconds, like.RetryMilliseconds, like.KeepOnReset);
        rebuilt.SetState(items, wasEnded);

        return rebuilt;
    }

    /// <summary>Finds the stream at a request path, the path as sent and without its query.</summary>
    /// <param name="path">The request path.</param>
    /// <param name="stream">The stream, when found.</param>
    /// <returns>Whether a stream is held at the path.</returns>
    public bool TryGet(string path, [NotNullWhen(true)] out ServerSentEventStream? stream)
    {
        ArgumentNullException.ThrowIfNull(path);
        lock (gate)
        {
            return streams.TryGetValue(path, out stream);
        }
    }

    /// <summary>
    /// Takes one of the <see cref="MaxReaders"/> places a response reading a stream holds. The place is given back when the
    /// returned value is disposed, or when <paramref name="exchangeEnded"/> is cancelled, whichever is first.
    /// </summary>
    /// <param name="exchangeEnded">Cancelled when the exchange ends, so a place whose response never started is not kept.</param>
    /// <returns>The place to dispose when the response ends; null when the instance already holds <see cref="MaxReaders"/> readers.</returns>
    public IDisposable? TryEnterReader(CancellationToken exchangeEnded)
    {
        if (Interlocked.Increment(ref readerCount) > MaxReaders)
        {
            Interlocked.Decrement(ref readerCount);

            return null;
        }

        return new ReaderPlace(this, exchangeEnded);
    }

    private static bool IsStreamPath(string path) =>
        path.StartsWith('/') && path.All(character => character is not ('*' or '?' or '#' or ' ') && !char.IsControl(character));

    private sealed class ReaderPlace : IDisposable
    {
        private readonly ServerSentEventStreams owner;
        private readonly CancellationTokenRegistration registration;
        private int released;

        public ReaderPlace(ServerSentEventStreams owner, CancellationToken exchangeEnded)
        {
            this.owner = owner;
            registration = exchangeEnded.Register(Dispose);
        }

        public void Dispose()
        {
            if (Interlocked.Exchange(ref released, 1) == 0)
            {
                Interlocked.Decrement(ref owner.readerCount);
                registration.Dispose();
            }
        }
    }
}
