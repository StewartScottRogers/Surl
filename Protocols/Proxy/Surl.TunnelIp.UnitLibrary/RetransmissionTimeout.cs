namespace Surl.TunnelIp;

/// <summary>
/// The retransmission timeout of one connection, computed as RFC 6298 section 2 says: 1 second before any measurement, then from the smoothed
/// round-trip time and its variation, never under 1 second or over 60 seconds, doubled by <see cref="BackOff"/> (section 5.5).
/// </summary>
internal sealed class RetransmissionTimeout
{
    internal static readonly TimeSpan Initial = TimeSpan.FromSeconds(1);
    internal static readonly TimeSpan Minimum = TimeSpan.FromSeconds(1);
    internal static readonly TimeSpan Maximum = TimeSpan.FromSeconds(60);

    /// <summary>What a timeout becomes at the end of a handshake that needed a retransmission (RFC 6298 section 5.7).</summary>
    internal static readonly TimeSpan AfterHandshakeRetransmission = TimeSpan.FromSeconds(3);

    /// <summary>The clock granularity G of RFC 6298: the timer's tick is a millisecond.</summary>
    private static readonly TimeSpan Granularity = TimeSpan.FromMilliseconds(1);

    private TimeSpan? smoothedRoundTrip;
    private TimeSpan roundTripVariation;

    /// <summary>The timeout to use now.</summary>
    internal TimeSpan Current { get; private set; } = Initial;

    /// <summary>Takes in one round-trip measurement (RFC 6298 section 2.2 for the first, 2.3 after) and recomputes the timeout, which also ends any backoff.</summary>
    internal void Measure(TimeSpan roundTrip)
    {
        if (smoothedRoundTrip is not { } smoothed)
        {
            smoothedRoundTrip = roundTrip;
            roundTripVariation = roundTrip / 2;
        }
        else
        {
            var deviation = TimeSpan.FromTicks(Math.Abs(smoothed.Ticks - roundTrip.Ticks));
            roundTripVariation = TimeSpan.FromTicks((3 * roundTripVariation.Ticks + deviation.Ticks) / 4);
            smoothedRoundTrip = TimeSpan.FromTicks((7 * smoothed.Ticks + roundTrip.Ticks) / 8);
        }

        var variationTerm = TimeSpan.FromTicks(Math.Max(Granularity.Ticks, 4 * roundTripVariation.Ticks));
        Current = Clamp(smoothedRoundTrip.Value + variationTerm);
    }

    /// <summary>Doubles the timeout after the retransmission timer expired (RFC 6298 section 5.5), up to the maximum.</summary>
    internal void BackOff() => Current = Clamp(Current * 2);

    /// <summary>Raises the timeout to 3 seconds when it is lower, as RFC 6298 section 5.7 asks once a SYN had to be retransmitted.</summary>
    internal void RaiseAfterHandshakeRetransmission() => Current = TimeSpan.FromTicks(Math.Max(Current.Ticks, AfterHandshakeRetransmission.Ticks));

    private static TimeSpan Clamp(TimeSpan value) => TimeSpan.FromTicks(Math.Clamp(value.Ticks, Minimum.Ticks, Maximum.Ticks));
}
