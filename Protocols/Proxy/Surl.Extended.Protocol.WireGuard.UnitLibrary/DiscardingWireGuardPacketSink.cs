namespace Surl.Extended.Protocol.WireGuard;

/// <summary>A packet sink that drops every packet: the peer's default until an IP endpoint is attached.</summary>
public sealed class DiscardingWireGuardPacketSink : IWireGuardPacketSink
{
    /// <summary>The one instance; it holds no state.</summary>
    public static DiscardingWireGuardPacketSink Instance { get; } = new();

    private DiscardingWireGuardPacketSink()
    {
    }

    /// <inheritdoc />
    public ValueTask ReceivePacketAsync(byte[] peerPublicKey, ReadOnlyMemory<byte> packet, CancellationToken cancellationToken) => ValueTask.CompletedTask;
}
