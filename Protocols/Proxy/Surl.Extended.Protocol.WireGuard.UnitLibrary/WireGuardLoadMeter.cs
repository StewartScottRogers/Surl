namespace Surl.Extended.Protocol.WireGuard;

/// <summary>
/// Counts the initiations the peer took for processing over the last <see cref="WireGuardLimits.LoadSpan"/> on the injected clock,
/// which is what "under load" means (ADR-0219 decision 2): more than <see cref="WireGuardLimits.UnderLoadInitiations"/> of them.
/// </summary>
internal sealed class WireGuardLoadMeter
{
    private readonly Queue<DateTimeOffset> taken = new();
    private readonly Lock gate = new();

    /// <summary>Whether more than <see cref="WireGuardLimits.UnderLoadInitiations"/> initiations were taken in the last span.</summary>
    public bool IsUnderLoad(DateTimeOffset now)
    {
        lock (gate)
        {
            Forget(now);

            return taken.Count > WireGuardLimits.UnderLoadInitiations;
        }
    }

    /// <summary>Notes one initiation taken for processing.</summary>
    public void Take(DateTimeOffset now)
    {
        lock (gate)
        {
            Forget(now);
            taken.Enqueue(now);
        }
    }

    private void Forget(DateTimeOffset now)
    {
        while (taken.TryPeek(out DateTimeOffset oldest) && now - oldest >= WireGuardLimits.LoadSpan)
        {
            taken.Dequeue();
        }
    }
}
