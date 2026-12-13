namespace Surl.WebSocketSubprotocol.Stomp;

/// <summary>
/// What reading one WebSocket message as a STOMP frame gave: a frame, a heart-beat (a message of nothing but line ends), or the
/// reason it is not a frame.
/// </summary>
/// <param name="Frame">The frame, or <see langword="null"/>.</param>
/// <param name="Problem">The fixed text saying what is wrong, or <see langword="null"/> when the message is a frame or a heart-beat.</param>
internal sealed record StompFrameReading(StompFrame? Frame, string? Problem)
{
    /// <summary>The reading of a message of nothing but line ends.</summary>
    public static StompFrameReading HeartBeat { get; } = new(null, null);

    /// <summary>Whether the message was a heart-beat, which says nothing but that the client is alive.</summary>
    public bool IsHeartBeat => Frame is null && Problem is null;
}
