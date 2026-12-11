using System.Net;
using System.Net.Sockets;
using Surl.Protocol.Abstractions;

namespace Surl.Networking;

/// <summary>
/// Opens a protocol server's outbound UDP flows to origins over UDP sockets (ADR-0216, decision 4): resolves
/// the host with <see cref="Dns"/>, keeps only the addresses the <see cref="AllowedOriginRule"/> admits -
/// resolving before checking - and connects a UDP socket to the first of them, so the flow delivers only
/// that destination's datagrams. The rule is the same object <see cref="SocketOriginConnector"/> holds, so
/// it also refuses the instance's own bound end points.
/// </summary>
/// <remarks>
/// The timeout covers resolution. Connecting a UDP socket sends nothing, so a destination that is not
/// listening is not noticed here; <see cref="OriginConnectionFailure.Refused"/> is never reported. When the
/// socket cannot be connected to an admitted address the next is tried, and the last failure is
/// <see cref="OriginConnectionFailure.Unreachable"/>.
/// </remarks>
public sealed class SocketUdpOriginConnector : IUdpOriginConnector
{
    private readonly AllowedOriginRule rule;
    private readonly TimeProvider timeProvider;
    private readonly Func<string, CancellationToken, Task<IPAddress[]>> resolve;
    private readonly Func<IPEndPoint, Socket> openConnectedSocket;

    /// <summary>
    /// Creates the connector.
    /// </summary>
    /// <param name="rule">Which origins may be reached, the one object the TCP connector holds.</param>
    /// <param name="timeProvider">Times the timeout; <see langword="null"/> for <see cref="TimeProvider.System"/>.</param>
    public SocketUdpOriginConnector(AllowedOriginRule rule, TimeProvider? timeProvider = null)
        : this(rule, timeProvider ?? TimeProvider.System, Dns.GetHostAddressesAsync, OpenConnectedSocket)
    {
    }

    /// <summary>
    /// Creates the connector over the given resolution and socket calls.
    /// </summary>
    /// <param name="rule">Which origins may be reached.</param>
    /// <param name="timeProvider">Times the timeout.</param>
    /// <param name="resolve">Resolves a host to its addresses.</param>
    /// <param name="openConnectedSocket">Makes a UDP socket connected to an end point.</param>
    internal SocketUdpOriginConnector(
        AllowedOriginRule rule,
        TimeProvider timeProvider,
        Func<string, CancellationToken, Task<IPAddress[]>> resolve,
        Func<IPEndPoint, Socket> openConnectedSocket)
    {
        ArgumentNullException.ThrowIfNull(rule);

        this.rule = rule;
        this.timeProvider = timeProvider;
        this.resolve = resolve;
        this.openConnectedSocket = openConnectedSocket;
    }

    /// <inheritdoc/>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="port"/> is not 1 to 65535.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> cut the connect off.</exception>
    public async ValueTask<IUdpOriginFlow> ConnectAsync(string host, int port, TimeSpan timeout, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrEmpty(host);
        ArgumentOutOfRangeException.ThrowIfLessThan(port, IPEndPoint.MinPort + 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(port, IPEndPoint.MaxPort);

        using var timeoutSource = new CancellationTokenSource(timeout, timeProvider);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeoutSource.Token);

        try
        {
            var addresses = await OriginResolution.ResolveAsync(resolve, host, linked.Token);

            return OpenFirst(host, OriginResolution.AdmittedEndPoints(rule, host, port, addresses));
        }
        catch (OperationCanceledException) when (timeoutSource.IsCancellationRequested && !cancellationToken.IsCancellationRequested)
        {
            throw new OriginConnectionException(
                OriginConnectionFailure.TimedOut, $"Origin {host}:{port} did not resolve within {timeout}.");
        }
    }

    internal static Socket OpenConnectedSocket(IPEndPoint target)
    {
        var socket = new Socket(target.AddressFamily, SocketType.Dgram, ProtocolType.Udp);

        try
        {
            socket.Connect(target);

            return socket;
        }
        catch (SocketException)
        {
            socket.Dispose();

            throw;
        }
    }

    private SocketUdpOriginFlow OpenFirst(string host, IPEndPoint[] targets)
    {
        OriginConnectionException? lastFailure = null;

        foreach (var target in targets)
        {
            try
            {
                return new SocketUdpOriginFlow(openConnectedSocket(target));
            }
            catch (SocketException exception)
            {
                lastFailure = new OriginConnectionException(
                    OriginConnectionFailure.Unreachable, $"Origin {host} could not be reached at {target}.", exception);
            }
        }

        throw lastFailure!;
    }
}
