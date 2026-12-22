namespace Surl.Extended.Protocol.WireGuard;

/// <summary>
/// The sliding window of whitepaper section 5.4.6 over the counters of one session's transport data: it remembers the highest
/// counter taken and which of the <see cref="WireGuardLimits.ReplayWindowSize"/> counters up to it were taken. A counter
/// already taken, a counter that fell out of the window and a counter at or past <see cref="WireGuardLimits.RejectAfterMessages"/>
/// are refused. It is not thread-safe: the session holds it under its own lock.
/// </summary>
internal sealed class WireGuardReplayWindow
{
    private readonly bool[] taken = new bool[WireGuardLimits.ReplayWindowSize];
    private ulong highest;
    private bool hasTaken;

    /// <summary>Takes <paramref name="counter"/> and says whether it was acceptable; call it only for an authenticated message.</summary>
    public bool TryTake(ulong counter)
    {
        if (counter >= WireGuardLimits.RejectAfterMessages)
        {
            return false;
        }

        if (!hasTaken || counter > highest)
        {
            Advance(counter);

            return true;
        }

        if (highest - counter >= WireGuardLimits.ReplayWindowSize || taken[Slot(counter)])
        {
            return false;
        }

        taken[Slot(counter)] = true;

        return true;
    }

    private void Advance(ulong counter)
    {
        ulong forgotten = hasTaken ? Math.Min(counter - highest, WireGuardLimits.ReplayWindowSize) : 0;
        for (ulong step = 1; step <= forgotten; step++)
        {
            taken[Slot(counter - forgotten + step)] = false;
        }

        highest = counter;
        hasTaken = true;
        taken[Slot(counter)] = true;
    }

    private static int Slot(ulong counter) => (int)(counter % WireGuardLimits.ReplayWindowSize);
}
