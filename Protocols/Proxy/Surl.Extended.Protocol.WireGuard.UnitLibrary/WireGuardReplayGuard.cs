namespace Surl.Extended.Protocol.WireGuard;

/// <summary>
/// The replay rule of whitepaper section 5.1: an initiation is taken only when its TAI64N timestamp is newer than the last
/// one taken from the same client. Timestamps are big-endian, so a byte-wise comparison orders them. It holds one timestamp
/// per allowed client, so it is as bounded as the configuration.
/// </summary>
internal sealed class WireGuardReplayGuard
{
    private readonly Dictionary<string, byte[]> latestByPeer = [];
    private readonly Lock gate = new();

    /// <summary>Takes <paramref name="timestamp"/> as the client's latest when it is newer than the last one, and says whether it was.</summary>
    public bool TryTake(string peerKey, ReadOnlySpan<byte> timestamp)
    {
        lock (gate)
        {
            if (latestByPeer.TryGetValue(peerKey, out byte[]? latest) && timestamp.SequenceCompareTo(latest) <= 0)
            {
                return false;
            }

            latestByPeer[peerKey] = timestamp.ToArray();

            return true;
        }
    }
}
