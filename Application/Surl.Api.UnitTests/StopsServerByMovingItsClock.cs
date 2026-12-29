namespace Surl.Api;

/// <summary>
/// Disposes a server, or a host of servers, that runs on a <see cref="ManualTimeProvider"/> and moves the clock until it
/// has stopped, so a connection a client left open costs no real time: the shutdown grace period (ADR-0196) and any QUIC
/// closing or draining period run out on that clock (BL-3073). Declare it after the server, so that it is disposed first.
/// </summary>
internal sealed class StopsServerByMovingItsClock(IAsyncDisposable server, ManualTimeProvider clock) : IAsyncDisposable
{
    public async ValueTask DisposeAsync()
    {
        var stopping = server.DisposeAsync().AsTask();
        while (!stopping.IsCompleted)
        {
            // Again and again: the server arms its timers as it stops.
            clock.Advance(TimeSpan.FromMinutes(1));
            await Task.WhenAny(stopping, Task.Delay(TimeSpan.FromMilliseconds(10)));
        }

        await stopping;
    }
}
