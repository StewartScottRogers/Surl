using Surl.MessageBus;

namespace Surl.WebSocketSubprotocol.Stomp;

/// <summary>
/// One subscription of a session (STOMP 1.2, "SUBSCRIBE"): the id the client chose, its <c>ack</c> mode, its place on the bus, and
/// whether the answer to its <c>SUBSCRIBE</c> is sent.
/// </summary>
/// <param name="id">The client's subscription id.</param>
/// <param name="requiresAcknowledgement">Whether the <c>ack</c> mode is <c>client</c> or <c>client-individual</c>.</param>
internal sealed class StompSubscription(string id, bool requiresAcknowledgement)
{
    /// <summary>The client's subscription id.</summary>
    public string Id { get; } = id;

    /// <summary>Whether a <c>MESSAGE</c> to it carries an <c>ack</c> header.</summary>
    public bool RequiresAcknowledgement { get; } = requiresAcknowledgement;

    /// <summary>Completed when the answer to the <c>SUBSCRIBE</c> has been sent, so no <c>MESSAGE</c> precedes its <c>RECEIPT</c>.</summary>
    public TaskCompletionSource Announced { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>The subscription on the bus; set before any message can be delivered to it.</summary>
    public BusSubscription? Bus { get; set; }
}
