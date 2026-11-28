using Surl.Protocol.Abstractions;

namespace Surl.Extended.Protocol.Mqtt5;

/// <summary>
/// The packets that end a connection - a refusing <c>CONNACK</c> and the broker's
/// <c>DISCONNECT</c> - each given <see cref="FarewellWriteDeadline"/> on the context's
/// <see cref="TimeProvider"/> from the decision to send it (ADR-0006 section 5, ADR-0093
/// decision 6), the stopping of the deliveries and the wait for the write gate included. Past it
/// the packet is given up on, which is noted, and the connection closes without an abort.
/// </summary>
internal sealed partial class Mqtt5BrokerConnection
{
    /// <summary>
    /// How long a refusing <c>CONNACK</c> or a <c>DISCONNECT</c> has to be written before the
    /// broker gives up on it.
    /// </summary>
    public static readonly TimeSpan FarewellWriteDeadline = TimeSpan.FromSeconds(1);

    // [MQTT5-3.14.2.1-2] (a MAY): when the server stops, the connection is told why before it
    // closes. The exchange's token has fired already, so only the deadline bounds the write.
    private async ValueTask SayServerShuttingDownAsync()
    {
        context.Log.Note("The server is stopping; sent DISCONNECT 0x8B and closed.");
        await SendDisconnectPacketAsync(Mqtt5ReasonCode.ServerShuttingDown, CancellationToken.None);
    }

    private ValueTask SendDisconnectPacketAsync(Mqtt5ReasonCode reasonCode, CancellationToken exchangeCancellation) =>
        SendFarewellAsync(
            new Mqtt5ReasonCodeAndPropertiesPacket(Mqtt5PacketType.Disconnect, reasonCode, []),
            $"DISCONNECT 0x{(byte)reasonCode:X2}",
            exchangeCancellation);

    // Stops the deliveries, so nothing follows the packet, then writes it.
    private async ValueTask SendFarewellAsync(Mqtt5Packet packet, string name, CancellationToken exchangeCancellation)
    {
        using var deadline = new CancellationTokenSource(FarewellWriteDeadline, context.TimeProvider);
        using var deadlineOrExchange = CancellationTokenSource.CreateLinkedTokenSource(exchangeCancellation, deadline.Token);
        try
        {
            await StopDeliveriesAsync(deadlineOrExchange.Token);
            await WriteBytesAsync(Mqtt5PacketEncoder.Encode(packet), deadlineOrExchange.Token);
        }
        catch (OperationCanceledException) when (!exchangeCancellation.IsCancellationRequested)
        {
            // A delivery still writing is not waited for again; closing the connection ends it.
            deliveriesRunning = Task.CompletedTask;
            context.Log.Note($"The {name} was not written within its {FarewellWriteDeadline.TotalSeconds}-second write deadline; the connection is closed without it.");
        }
    }
}
