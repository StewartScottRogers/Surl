using Surl.MessageBus;

namespace Surl.WebSocketSubprotocol.Stomp;

/// <summary>
/// One subscription of a session (STOMP 1.2, "SUBSCRIBE"): the id the client chose, its <c>ack</c> mode, its place on the bus (a
/// topic subscription or a queue consumer), and whether the answer to its <c>SUBSCRIBE</c> is sent.
/// </summary>
/// <param name="id">The client's subscription id.</param>
/// <param name="ackMode">The subscription's <c>ack</c> mode.</param>
internal sealed class StompSubscription(string id, StompAckMode ackMode)
{
    /// <summary>The client's subscription id.</summary>
    public string Id { get; } = id;

    /// <summary>The subscription's <c>ack</c> mode.</summary>
    public StompAckMode AckMode { get; } = ackMode;

    /// <summary>Whether a <c>MESSAGE</c> to it carries an <c>ack</c> header.</summary>
    public bool RequiresAcknowledgement => AckMode != StompAckMode.Auto;

    /// <summary>Completed when the answer to the <c>SUBSCRIBE</c> has been sent, so no <c>MESSAGE</c> precedes its <c>RECEIPT</c>.</summary>
    public TaskCompletionSource Announced { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>The topic subscription on the bus, when the destination is a <c>/topic/</c>; set before any message can be delivered to it.</summary>
    public BusSubscription? Topic { get; set; }

    /// <summary>The queue consumer on the bus, when the destination is a <c>/queue/</c>; started once the <c>SUBSCRIBE</c> is answered.</summary>
    public BusQueueConsumer? Queue { get; set; }

    /// <summary>Ends it on the bus; a queue consumer's unacknowledged messages go back to the queue.</summary>
    public void End()
    {
        Topic?.Dispose();
        Queue?.Dispose();
    }
}
