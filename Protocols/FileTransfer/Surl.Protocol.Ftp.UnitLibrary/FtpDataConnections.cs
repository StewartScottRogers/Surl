using System.Net;
using System.Net.Sockets;
using System.Text;
using Surl.Protocol.Abstractions;

namespace Surl.Protocol.Ftp;

/// <summary>
/// One control connection's data-connection state: the passive listener <c>EPSV</c> or
/// <c>PASV</c> started, or the target <c>EPRT</c> or <c>PORT</c> named, and the answers to those
/// four commands (ADR-0052, decision 6). Every listener and connection comes from the exchange's
/// <see cref="ExchangeContext.DataConnections"/>; nothing here constructs a transport.
/// </summary>
/// <remarks>
/// At most one of a passive listener and an active target is held at a time, and each new
/// <c>EPSV</c>, <c>PASV</c>, <c>EPRT</c> or <c>PORT</c> replaces it. <see cref="OpenAsync"/>
/// spends it: each data connection carries one transfer. An active target must have the control
/// connection's real peer address (<see cref="ExchangeContext.TransportRemoteEndPoint"/>, not one a
/// PROXY protocol header claims), compared after IPv4-mapping, and a port of 1024 or above (RFC 2577,
/// section 3). After <c>EPSV ALL</c> only <c>EPSV</c> is answered (RFC 2428, section 4). The
/// passive accept, the active connect and the data connection's TLS handshake each wait at most
/// one head timeout of the exchange's. It is not safe for concurrent calls.
/// </remarks>
internal sealed class FtpDataConnections : IAsyncDisposable
{
    /// <summary>The reply when no data connection could be opened.</summary>
    public const string CannotOpenDataConnection = "425 Cannot open data connection";

    private const string OnlyExtendedPassive = "503 Only EPSV after EPSV ALL";

    private readonly IConnection controlConnection;
    private readonly ExchangeContext context;
    private IPassiveDataListener? passiveListener;
    private IPEndPoint? activeTarget;
    private IConnection? dialledConnection;
    private bool onlyExtendedPassiveAnswered;

    /// <summary>
    /// Creates the data-connection state of <paramref name="controlConnection"/>.
    /// </summary>
    /// <param name="controlConnection">The control connection whose addresses the data connections must share.</param>
    /// <param name="context">The exchange: its data-connection opener, head timeout, log and cancellation token.</param>
    public FtpDataConnections(IConnection controlConnection, ExchangeContext context)
    {
        this.controlConnection = controlConnection;
        this.context = context;
    }

    /// <summary>
    /// Whether an <c>EPSV</c>, <c>PASV</c>, <c>EPRT</c> or <c>PORT</c> has prepared a data
    /// connection the next transfer can open.
    /// </summary>
    public bool IsPrepared => passiveListener is not null || activeTarget is not null;

    /// <summary>
    /// The comma-separated host <c>PASV</c>'s <c>227</c> names in place of the control connection's own,
    /// or <see langword="null"/> for the real one (upstream test case <c>PASVBADIP</c>, ADR-0156).
    /// </summary>
    public string? ReportedPassiveHost { get; set; }

    /// <summary>
    /// Whether <c>EPRT</c> and <c>PORT</c> dial their target before they are answered, rather than at the
    /// transfer command. Only an upstream test case sets it: upstream's test server dials at once, which
    /// case 766 needs so curl refuses the connection before it sends <c>SIZE</c>. A dial that fails is
    /// still answered <c>200</c>, and the transfer dials again.
    /// </summary>
    public bool DialsActiveTargetAtOnce { get; set; }

    /// <summary>
    /// Whether data connections are TLS: the protection level <c>PROT P</c> sets and
    /// <c>PROT C</c> clears (ADR-0052, decision 5).
    /// </summary>
    public bool IsProtected { get; set; }

    /// <summary>
    /// Runs the server side of a TLS handshake on <paramref name="dataConnection"/> when
    /// <see cref="IsProtected"/>; a fresh handshake, never tied to the control connection's
    /// session (ADR-0052, decision 5). The handshake has one whole
    /// <see cref="ExchangeLimits.HeadTimeout"/> of its own, from this call (ADR-0006, Amendment
    /// 6, decision 4).
    /// </summary>
    /// <param name="dataConnection">The data connection just opened.</param>
    /// <returns>
    /// <see langword="true"/> when the connection is ready for the transfer; <see langword="false"/>
    /// when the handshake failed, and the connection has been reset, or was not complete within the
    /// head timeout: that connection is not reset, and the caller closes it by disposing it.
    /// </returns>
    /// <exception cref="OperationCanceledException">
    /// The exchange was cancelled during the handshake: nothing is reset, and the caller closes the
    /// connection by disposing it.
    /// </exception>
    public async ValueTask<bool> ProtectAsync(IConnection dataConnection)
    {
        if (!IsProtected)
        {
            return true;
        }

        try
        {
            if (await FtpProtocolServer.TryUpgradeToTlsWithinHeadTimeoutAsync(dataConnection, context))
            {
                return true;
            }

            context.Log.Note("The TLS handshake on the data connection was not complete within the head timeout; closed it and answered 425.");
            return false;
        }
        catch (Exception exception) when (exception is TlsHandshakeException or IOException)
        {
            dataConnection.Abort();
            context.Log.Note($"The TLS handshake on the data connection failed ({(exception as TlsHandshakeException)?.OperatorReason ?? exception.Message}); answered 425.");
            return false;
        }
    }

    /// <summary>
    /// Answers <c>EPSV</c>, <c>EPSV 1</c>, <c>EPSV 2</c> and <c>EPSV ALL</c>.
    /// </summary>
    /// <param name="argument">The argument as sent, or <see langword="null"/>.</param>
    /// <returns>The reply.</returns>
    public async ValueTask<string> AnswerExtendedPassiveAsync(byte[]? argument)
    {
        switch (argument is null ? "1" : Encoding.Latin1.GetString(argument).ToUpperInvariant())
        {
            case "1" or "2":
                return await StartPassiveListenerAsync() is { } listener
                    ? $"229 Entering Extended Passive Mode (|||{listener.LocalEndPoint.Port}|)"
                    : CannotOpenDataConnection;
            case "ALL":
                onlyExtendedPassiveAnswered = true;
                return "200 EPSV ALL accepted";
            default:
                return FtpActiveTargetParser.UnsupportedNetworkProtocol;
        }
    }

    /// <summary>
    /// Answers <c>PASV</c>, naming the control connection's local IPv4 address and the
    /// listener's port.
    /// </summary>
    /// <returns>The reply.</returns>
    public async ValueTask<string> AnswerPassiveAsync()
    {
        if (onlyExtendedPassiveAnswered)
        {
            return OnlyExtendedPassive;
        }

        if (IPv4AddressOf(controlConnection.LocalEndPoint) is not { } address)
        {
            return "425 Use EPSV on IPv6";
        }

        if (await StartPassiveListenerAsync() is not { } listener)
        {
            return CannotOpenDataConnection;
        }

        var port = listener.LocalEndPoint.Port;
        return $"227 Entering Passive Mode ({ReportedPassiveHost ?? string.Join(',', address.GetAddressBytes())},{port / 256},{port % 256})";
    }

    /// <summary>
    /// Answers <c>EPRT</c> (<paramref name="isExtended"/>) or <c>PORT</c>.
    /// </summary>
    /// <param name="argument">The argument as sent, or <see langword="null"/>.</param>
    /// <param name="isExtended">Whether the command is <c>EPRT</c>.</param>
    /// <returns>The reply.</returns>
    public async ValueTask<string> AnswerActiveAsync(byte[]? argument, bool isExtended)
    {
        if (onlyExtendedPassiveAnswered)
        {
            return OnlyExtendedPassive;
        }

        if (ReadActiveTarget(argument, isExtended, out var refusal) is not { } target)
        {
            return refusal;
        }

        await ReleaseAsync();
        activeTarget = target;
        if (DialsActiveTargetAtOnce)
        {
            dialledConnection = await TryOpenAsync("the transfer dials again");
        }

        return $"200 {(isExtended ? "EPRT" : "PORT")} command successful";
    }

    /// <summary>
    /// Opens the data connection <see cref="IsPrepared"/> says is ready: accepts it on the
    /// passive listener, or dials the active target (unless <see cref="DialsActiveTargetAtOnce"/> already
    /// has), and spends the preparation either way.
    /// </summary>
    /// <returns>The data connection, or <see langword="null"/> when none could be opened.</returns>
    public async ValueTask<IConnection?> OpenAsync()
    {
        var dataConnection = dialledConnection ?? await TryOpenAsync("answered 425");
        dialledConnection = null;
        await ReleaseAsync();
        return dataConnection;
    }

    /// <summary>
    /// Disposes the passive listener, if one is still waiting, and a dialled connection no transfer used.
    /// </summary>
    /// <returns>A task that completes when it is disposed.</returns>
    public ValueTask DisposeAsync() => ReleaseAsync();

    // The real peer every data connection is checked against, never an address the peer only claims (ADR-0239,
    // section 4). Where the context names no other, it is the control connection's own.
    private EndPoint RealPeer =>
        context.TransportRemoteEndPoint.Equals(context.RemoteEndPoint)
            ? controlConnection.RemoteEndPoint
            : context.TransportRemoteEndPoint;

    private async ValueTask<IPassiveDataListener?> StartPassiveListenerAsync()
    {
        await ReleaseAsync();
        try
        {
            passiveListener = await context.DataConnections.StartPassiveListenerAsync(
                controlConnection.LocalEndPoint, RealPeer, context.CancellationToken);
            return passiveListener;
        }
        catch (DataConnectionException exception)
        {
            context.Log.Note($"No passive data listener was started ({exception.Failure}); answered 425.");
            return null;
        }
    }

    // The listener accepts one connection and is then released whether or not one arrived; if
    // the exchange is cancelled meanwhile, DisposeAsync releases it.
    private async ValueTask<IConnection?> TryOpenAsync(string consequenceOfFailure)
    {
        try
        {
            return passiveListener is { } listener
                ? await listener.AcceptAsync(context.Limits.HeadTimeout, context.CancellationToken)
                : await context.DataConnections.ConnectActiveAsync(
                    RealPeer, activeTarget!, context.Limits.HeadTimeout, context.CancellationToken);
        }
        catch (DataConnectionException exception)
        {
            context.Log.Note($"No data connection was opened ({exception.Failure}); {consequenceOfFailure}.");
            return null;
        }
    }

    private async ValueTask ReleaseAsync()
    {
        activeTarget = null;
        if (dialledConnection is { } unused)
        {
            dialledConnection = null;
            await unused.DisposeAsync();
        }

        if (passiveListener is { } listener)
        {
            passiveListener = null;
            await listener.DisposeAsync();
        }
    }

    // Only the peer's own address, at a port of 1024 or above, may be dialled (RFC 2577,
    // section 3: bounce attacks).
    private IPEndPoint? ReadActiveTarget(byte[]? argument, bool isExtended, out string refusal)
    {
        refusal = FtpActiveTargetParser.SyntaxError;
        var target = argument is null ? null
            : isExtended ? FtpActiveTargetParser.ParseExtended(argument, out refusal)
            : FtpActiveTargetParser.ParsePort(argument);
        if (target is null)
        {
            return null;
        }

        refusal = "501 Address must be your own, port 1024 or above";
        return IsPeerAddress(target.Address) && target.Port >= 1024 ? target : null;
    }

    // A control connection over a Unix domain socket has no peer IP address; its peer is on this
    // machine, so any loopback address is its own (ADR-0094, decision 2; BL-605).
    private bool IsPeerAddress(IPAddress address) =>
        RealPeer switch
        {
            IPEndPoint peer => Unmapped(peer.Address).Equals(Unmapped(address)),
            UnnamedUnixSocketPeer or UnixDomainSocketEndPoint => IPAddress.IsLoopback(Unmapped(address)),
            _ => false,
        };

    // The IPv4 address PASV names: the control connection's own, or loopback when the control
    // connection came over a Unix domain socket, where the passive listener binds loopback.
    private static IPAddress? IPv4AddressOf(EndPoint endPoint) =>
        endPoint switch
        {
            IPEndPoint { Address: var address } when Unmapped(address) is { AddressFamily: AddressFamily.InterNetwork } unmapped => unmapped,
            UnixDomainSocketEndPoint => IPAddress.Loopback,
            _ => null,
        };

    private static IPAddress Unmapped(IPAddress address) => address.IsIPv4MappedToIPv6 ? address.MapToIPv4() : address;
}
