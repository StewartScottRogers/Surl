using Surl.Http3;
using Surl.Protocol.Abstractions;

namespace Surl.Extended.Protocol.Masque;

/// <summary>
/// An <see cref="IMasqueTunnelStream"/> that asks the exchange's fault plan at every HTTP Datagram it receives and sends, in
/// either tunnel (ADR-0216 decision 6 item 4): the point is at <see cref="FaultStage.Command"/> with scheme <c>masque</c>, the
/// <c>CONNECT</c>'s path, and <see cref="ReceiveCommand"/> for a datagram from the client or <see cref="SendCommand"/> for one
/// to the client. A <see cref="FaultKind.Delay"/> rule holds the datagram on the injected clock and a
/// <see cref="FaultKind.Drop"/> rule discards it, each publishing a <see cref="FaultAppliedEvent"/>; a rule of another kind is
/// not applied to a datagram. A delay's hold also ends when the token given to the read or send is cancelled (the tunnel has
/// ended), over HTTP/3 when the client abandons the request stream, and on an upgraded connection when the client closes or
/// resets it (<see cref="MasqueClientDepartureWatch"/>); each throws <see cref="OperationCanceledException"/>.
/// </summary>
/// <param name="inner">The session's stream.</param>
/// <param name="context">The exchange: its fault plan, clock, log and events.</param>
/// <param name="path">The <c>CONNECT</c>'s path, as sent.</param>
/// <param name="accountName">The account that logged in, or <see langword="null"/>.</param>
/// <param name="requestStream">The HTTP/3 request stream, or <see langword="null"/> on an upgraded connection.</param>
/// <param name="upgradedConnection">The upgraded connection, or <see langword="null"/> over HTTP/3.</param>
internal sealed class MasqueFaultingTunnelStream(
    IMasqueTunnelStream inner,
    ExchangeContext context,
    string path,
    string? accountName,
    Http3RequestStream? requestStream = null,
    IConnection? upgradedConnection = null) : IMasqueTunnelStream
{
    private readonly MasqueClientDepartureWatch? departureWatch =
        upgradedConnection is null ? null : new MasqueClientDepartureWatch(upgradedConnection, context.Log);

    /// <summary>The <see cref="FaultPoint.Command"/> of a datagram that arrived from the client.</summary>
    public const string ReceiveCommand = "receive";

    /// <summary>The <see cref="FaultPoint.Command"/> of a datagram about to be sent to the client.</summary>
    public const string SendCommand = "send";

    /// <inheritdoc />
    public async Task<Http3Capsule?> ReadCapsuleAsync(CancellationToken cancellationToken)
    {
        while (await ReadInnerCapsuleAsync(cancellationToken) is { } capsule)
        {
            if (capsule.Type != Http3Capsule.DatagramType || !await IsDroppedAsync(ReceiveCommand, cancellationToken))
            {
                return capsule;
            }
        }

        return null;
    }

    /// <inheritdoc />
    public Task WriteCapsuleAsync(Http3Capsule capsule, CancellationToken cancellationToken) => inner.WriteCapsuleAsync(capsule, cancellationToken);

    /// <inheritdoc />
    public async ValueTask<byte[]?> ReceiveDatagramAsync(CancellationToken cancellationToken)
    {
        while (await inner.ReceiveDatagramAsync(cancellationToken) is { } payload)
        {
            if (!await IsDroppedAsync(ReceiveCommand, cancellationToken))
            {
                return payload;
            }
        }

        return null;
    }

    /// <inheritdoc />
    public async ValueTask<bool> SendHttpDatagramAsync(ReadOnlyMemory<byte> payload, CancellationToken cancellationToken) =>
        !await IsDroppedAsync(SendCommand, cancellationToken) && await inner.SendHttpDatagramAsync(payload, cancellationToken);

    private Task<Http3Capsule?> ReadInnerCapsuleAsync(CancellationToken cancellationToken) =>
        departureWatch is null
            ? inner.ReadCapsuleAsync(cancellationToken)
            : departureWatch.ReadAsync(() => inner.ReadCapsuleAsync(cancellationToken));

    private async ValueTask<bool> IsDroppedAsync(string command, CancellationToken cancellationToken)
    {
        var point = new FaultPoint(FaultStage.Command)
        {
            ExchangeId = context.ExchangeId,
            ListenUrl = ReportedListenUrl.Format(context.ListenUrl),
            Scheme = context.Scheme,
            Account = accountName,
            Path = path,
            Command = command,
        };
        using var cutOff = CancellationTokenSource.CreateLinkedTokenSource(context.CancellationToken, cancellationToken, departureWatch?.ClientLeft ?? CancellationToken.None);
        var rule = requestStream is null
            ? await ApplyOnConnectionAsync(point, cutOff.Token)
            : await requestStream.UntilClientAbandonsAsync(token => ApplyFaultAsync(point, token), cutOff.Token);
        return rule is { Kind: FaultKind.Drop };
    }

    private async Task<FaultRule?> ApplyOnConnectionAsync(FaultPoint point, CancellationToken cancellationToken)
    {
        var applying = ApplyFaultAsync(point, cancellationToken);
        using var hold = applying.IsCompleted ? null : departureWatch?.Hold();
        return await applying;
    }

    private Task<FaultRule?> ApplyFaultAsync(FaultPoint point, CancellationToken cancellationToken) =>
        CommandStageFaults.FindAndApplyAsync(context with { CancellationToken = cancellationToken }, point, path).AsTask();
}
