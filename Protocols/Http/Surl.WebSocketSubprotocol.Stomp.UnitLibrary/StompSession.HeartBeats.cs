namespace Surl.WebSocketSubprotocol.Stomp;

/// <summary>
/// The session's heart-beating (STOMP 1.2, "Heart-beating"), timed on the injected <see cref="TimeProvider"/>: a lone line end is
/// sent every negotiated interval, and the connection is closed when nothing arrives for twice the interval the client owes.
/// </summary>
internal sealed partial class StompSession
{
    private ITimer? outgoingHeartBeats;
    private ITimer? incomingWatch;
    private TimeSpan incomingLimit;

    private void StartHeartBeats(StompHeartBeat client, StompHeartBeat server)
    {
        var outgoing = StompHeartBeat.Negotiated(server.CanSendEvery, client.WantsEvery);
        var incoming = StompHeartBeat.Negotiated(client.CanSendEvery, server.WantsEvery);
        lock (gate)
        {
            if (disposed == 1)
            {
                return;
            }

            if (outgoing > 0)
            {
                var interval = TimeSpan.FromMilliseconds(outgoing);
                outgoingHeartBeats = context.TimeProvider.CreateTimer(_ => _ = IgnoringAGoneSenderAsync(SendHeartBeatAsync), null, interval, interval);
            }

            if (incoming > 0)
            {
                incomingLimit = TimeSpan.FromMilliseconds(incoming * 2);
                incomingWatch = context.TimeProvider.CreateTimer(_ => _ = IgnoringAGoneSenderAsync(TimeOutAsync), null, incomingLimit, Timeout.InfiniteTimeSpan);
            }
        }
    }

    // Anything the client sends is proof of life ("Heart-beating"), so every message starts the wait again.
    private void WatchIncoming()
    {
        lock (gate)
        {
            incomingWatch?.Change(incomingLimit, Timeout.InfiniteTimeSpan);
        }
    }

    private Task SendHeartBeatAsync() => context.Sender.SendTextAsync("\n");

    private Task TimeOutAsync() =>
        FailAsync(StompErrors.Frame(StompErrors.HeartBeatTimeout, "The client sent nothing within twice the agreed heart-beat interval", null, null), ProtocolErrorClose);
}
