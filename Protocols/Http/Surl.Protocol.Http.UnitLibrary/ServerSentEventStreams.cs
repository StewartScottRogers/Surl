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

    private readonly object gate = new();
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

    /// <summary>Adds a stream.</summary>
    /// <param name="path">The request path: it starts with <c>/</c> and holds no <c>*</c>, <c>?</c>, <c>#</c>, space or control character.</param>
    /// <param name="file">The events the stream starts with.</param>
    /// <param name="open">Whether a response stays open after the events held.</param>
    /// <returns>The stream added.</returns>
    /// <exception cref="ArgumentException">The path is not one a stream can have, is held already, or the instance holds the most streams.</exception>
    public ServerSentEventStream Add(string path, ServerSentEventFile file, bool open)
    {
        ArgumentNullException.ThrowIfNull(path);
        ArgumentNullException.ThrowIfNull(file);
        if (!IsStreamPath(path))
        {
            throw new ArgumentException("The path must start with / and hold no *, ?, #, space or control character.", nameof(path));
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

            var stream = new ServerSentEventStream(path, file, open);
            streams.Add(path, stream);
            return stream;
        }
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

    private static bool IsStreamPath(string path) =>
        path.StartsWith('/') && path.All(character => character is not ('*' or '?' or '#' or ' ') && !char.IsControl(character));
}
