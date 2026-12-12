namespace Surl.TunnelIp;

/// <summary>A TCP segment (RFC 9293 section 3.1), with the one option this library uses, the maximum segment size.</summary>
/// <param name="SourcePort">The sender's port.</param>
/// <param name="DestinationPort">The receiver's port.</param>
/// <param name="Sequence">The sequence number of the first sequence-space byte the segment carries (the SYN, then data, then the FIN).</param>
/// <param name="Acknowledgement">The next sequence number the sender expects; meaningful when <see cref="TcpFlags.Ack"/> is set.</param>
/// <param name="Flags">The control bits.</param>
/// <param name="Window">The receive window the sender advertises, in bytes (no window scaling).</param>
/// <param name="MaxSegmentSize">The MSS option (kind 2), or null when the segment carries none.</param>
/// <param name="Payload">The data bytes.</param>
public sealed record TcpSegment(
    ushort SourcePort,
    ushort DestinationPort,
    uint Sequence,
    uint Acknowledgement,
    TcpFlags Flags,
    ushort Window,
    ushort? MaxSegmentSize,
    ReadOnlyMemory<byte> Payload)
{
    /// <summary>How many sequence numbers the segment uses: its data bytes plus one each for a SYN and a FIN.</summary>
    public int SequenceLength =>
        Payload.Length + (Flags.HasFlag(TcpFlags.Syn) ? 1 : 0) + (Flags.HasFlag(TcpFlags.Fin) ? 1 : 0);
}
