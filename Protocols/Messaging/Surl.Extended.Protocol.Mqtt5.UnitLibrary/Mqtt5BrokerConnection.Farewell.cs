using Surl.Protocol.Abstractions;

namespace Surl.Extended.Protocol.Mqtt5;

/// <summary>
/// How a connection ends when the broker ends it. The packets that say so - a refusing
/// <c>CONNACK</c> and the broker's <c>DISCONNECT</c> - are each given
/// <see cref="FarewellWriteDeadline"/> on the context's <see cref="TimeProvider"/> from the
/// decision to send it (ADR-0006 section 5, ADR-0093 decision 6), the stopping of the deliveries
/// and the wait for the write gate included. Past it the packet is given up on, which is noted,
/// and the connection closes without an abort. A refusing <c>CONNACK</c> is cut off at the first
/// head clock's deadline too when that comes first (ADR-0093 decision 8). An exchange cancelled
/// for a limit says nothing (ADR-0093 decision 8), and its deliveries get the same deadline to
/// stop.
/// </summary>
internal sealed partial class Mqtt5BrokerConnection
{
    /// <summary>
    /// How long a refusing <c>CONNACK</c> or a <c>DISCONNECT</c> has to be written before the
    /// broker gives up on it.
    /// </summary>
    public static readonly TimeSpan FarewellWriteDeadline = TimeSpan.FromSeconds(1);

    // The engine cancels a connected exchange for a limit or because the server is stopping.
    private ValueTask AnswerCancellationAsync() =>
        context.IsCancelledForALimit ? CloseForALimitAsync() : SayServerShuttingDownAsync();

    // --idle-timeout and --max-time close with no bytes. The exchange's token has fired already,
    // so only the deadline bounds the wait for a delivery that is still writing.
    private ValueTask CloseForALimitAsync()
    {
        context.Log.Note("The exchange was cancelled for a limit; closed with no bytes.");
        return EndWithinFarewellDeadlineAsync(
            StopDeliveriesAsync,
            $"A delivery in progress did not stop within {FarewellWriteDeadline.TotalSeconds} second; the connection is closed without waiting for it.",
            CancellationToken.None);
    }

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

    // Stops the deliveries, so nothing follows the packet, then writes it. cutOff also ends the
    // write: the exchange's token, or the head clock's deadline for a refusing CONNACK.
    private ValueTask SendFarewellAsync(Mqtt5Packet packet, string name, CancellationToken cutOff) =>
        EndWithinFarewellDeadlineAsync(
            async cancellationToken =>
            {
                await StopDeliveriesAsync(cancellationToken);
                await WriteBytesAsync(Mqtt5PacketEncoder.Encode(packet), cancellationToken);
            },
            $"The {name} was not written within its {FarewellWriteDeadline.TotalSeconds}-second write deadline; the connection is closed without it.",
            cutOff);

    // Runs the end of a connection under the deadline; past it, notes what was given up on. When
    // cutOff fires instead, the cancellation is thrown for its owner to note.
    private async ValueTask EndWithinFarewellDeadlineAsync(
        Func<CancellationToken, ValueTask> end,
        string givenUpNote,
        CancellationToken cutOff)
    {
        using var deadline = new CancellationTokenSource(FarewellWriteDeadline, context.TimeProvider);
        using var deadlineOrCutOff = CancellationTokenSource.CreateLinkedTokenSource(cutOff, deadline.Token);
        try
        {
            await end(deadlineOrCutOff.Token);
        }
        catch (OperationCanceledException) when (!cutOff.IsCancellationRequested)
        {
            // A delivery still writing is not waited for again; closing the connection ends it.
            deliveriesRunning = Task.CompletedTask;
            context.Log.Note(givenUpNote);
        }
    }
}
