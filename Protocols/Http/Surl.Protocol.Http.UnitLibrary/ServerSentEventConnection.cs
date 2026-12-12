namespace Surl.Protocol.Http;

/// <summary>
/// One response an instance began for an event stream, as <c>read_connections</c> reports it (ADR-0220 decision 7): which stream, what
/// the client sent as <c>Last-Event-ID</c>, how the response began, what it has sent and where it stands. Safe for use from many
/// connections; the values read are one consistent set.
/// </summary>
public sealed class ServerSentEventConnection
{
    private readonly object gate = new();
    private readonly ServerSentEventStream stream;
    private int eventsSent;
    private long bytesSent;
    private ServerSentEventConnectionState state = ServerSentEventConnectionState.Open;

    internal ServerSentEventConnection(ServerSentEventStream stream, string? lastEventId, ServerSentEventResume resume, int firstEventIndex)
    {
        this.stream = stream;
        LastEventId = lastEventId;
        Resume = resume;
        FirstEventIndex = firstEventIndex;
        stream.EnterReader();
    }

    /// <summary>The path of the stream read.</summary>
    public string Path => stream.Path;

    /// <summary>The request's <c>Last-Event-ID</c> as received; null when it sent none.</summary>
    public string? LastEventId { get; }

    /// <summary>How the response began.</summary>
    public ServerSentEventResume Resume { get; }

    /// <summary>The index of the first item the response sends.</summary>
    public int FirstEventIndex { get; }

    /// <summary>How many whole events, comment items and keep-alives the response has written.</summary>
    public int EventsSent
    {
        get
        {
            lock (gate)
            {
                return eventsSent;
            }
        }
    }

    /// <summary>How many bytes of stream text the response has written, a piece cut by a fault included as far as it was written.</summary>
    public long BytesSent
    {
        get
        {
            lock (gate)
            {
                return bytesSent;
            }
        }
    }

    /// <summary>Where the response stands.</summary>
    public ServerSentEventConnectionState State
    {
        get
        {
            lock (gate)
            {
                return state;
            }
        }
    }

    internal void AddBytes(long count)
    {
        lock (gate)
        {
            bytesSent += count;
        }
    }

    internal void AddEvent()
    {
        lock (gate)
        {
            eventsSent++;
        }
    }

    /// <summary>Records how the response ended and gives back its place as a reader of the stream.</summary>
    /// <param name="final">Where the response ended: finished, ended or dropped.</param>
    public void Finish(ServerSentEventConnectionState final)
    {
        lock (gate)
        {
            state = final;
        }

        stream.LeaveReader();
    }
}
