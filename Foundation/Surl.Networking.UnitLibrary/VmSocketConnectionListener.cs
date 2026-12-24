using System.Net;
using System.Net.Sockets;
using Surl.Protocol.Abstractions;

namespace Surl.Networking;

/// <summary>
/// Listens for connections on the Hyper-V socket or vsock a listen URL names in
/// <see cref="ListenUrl.VmSocket"/> and hands each accepted connection out as an
/// <see cref="IConnection"/> (ADR-0218, decisions 3 to 6 and 8).
/// </summary>
/// <remarks>
/// <para>
/// This is the only code that constructs the raw-family sockets: <c>AF_HYPERV</c> with
/// <c>HV_PROTOCOL_RAW</c> and <c>AF_VSOCK</c>, bound through <see cref="VmSocketEndPoint"/>. It never
/// reads or writes the registry: a Hyper-V service that is not registered under
/// <c>GuestCommunicationServices</c> is refused <see cref="ListenerBindFailure.VmSocketServiceNotRegistered"/>.
/// A Hyper-V socket off Windows and a vsock off Linux are refused <see cref="ListenerBindFailure.VmSocketUnsupported"/>,
/// and a machine without the family <see cref="ListenerBindFailure.VmSocketFamilyUnavailable"/>.
/// </para>
/// <para>
/// When the endpoint names one VM id, a connection from any other VM is closed unanswered.
/// The decisions live in <see cref="VmSocketBindRules"/>. <see cref="AcceptAsync"/> is meant for one
/// caller at a time. The connection limits are the serving engine's, which counts the connections
/// this listener hands out as it counts any listener's.
/// </para>
/// </remarks>
public sealed class VmSocketConnectionListener : IConnectionListener
{
    private readonly Socket listeningSocket;
    private readonly VmSocketAddress address;
    private readonly AcceptRace<Socket> acceptRace;
    private readonly ServerTlsHandshake? tlsHandshake;
    private readonly TimeProvider timeProvider;
    private readonly EndPoint localEndPoint;
    private Action<EndPoint?, string>? reportRefusedPeer;
    private Func<Socket, EndPoint?> readRemoteEndPoint = RemoteEndPointOf;

    private VmSocketConnectionListener(
        ListenUrl listenUrl, VmSocketAddress address, Socket listeningSocket, ServerTlsSettings? tlsSettings, TimeProvider timeProvider)
    {
        this.address = address;
        this.listeningSocket = listeningSocket;
        localEndPoint = Describe(listeningSocket.LocalEndPoint)!;
        ListenUrl = listenUrl with { VmSocket = VmSocketBindRules.ResolveBound(address, localEndPoint) };
        tlsHandshake = ServerTlsHandshake.ForListener(tlsSettings, listenUrl);
        this.timeProvider = timeProvider;
        acceptRace = new AcceptRace<Socket>(1, AcceptFromSocketAsync, ReleaseSocket);
    }

    /// <inheritdoc/>
    public ListenUrl ListenUrl { get; }

    /// <inheritdoc/>
    public IReadOnlyList<EndPoint> BoundEndPoints => [localEndPoint];

    /// <inheritdoc/>
    /// <remarks>
    /// Each connection closed unanswered for the wrong VM (<see cref="PeerRefusedEvent.WrongVirtualMachine"/>) or an
    /// unreadable peer (<see cref="PeerRefusedEvent.PeerUnreadable"/>) is reported; one admitted is not (ADR-0218, decision 6).
    /// </remarks>
    public void ReportRefusedPeersTo(Action<EndPoint?, string> report)
    {
        ArgumentNullException.ThrowIfNull(report);
        reportRefusedPeer = report;
    }

    /// <summary>
    /// Binds the virtual machine socket <paramref name="listenUrl"/> names in <see cref="ListenUrl.VmSocket"/>
    /// and starts listening for connections.
    /// </summary>
    /// <param name="listenUrl">What to listen on; its <see cref="ListenUrl.VmSocket"/> is set.</param>
    /// <param name="tlsSettings">The TLS settings for accepted connections, or <see langword="null"/> for connections that cannot be secured.</param>
    /// <param name="cancellationToken">Cuts the start off.</param>
    /// <param name="timeProvider">Times each accepted connection's closes; <see langword="null"/> for <see cref="TimeProvider.System"/>.</param>
    /// <returns>The listener; its listen URL is <paramref name="listenUrl"/>.</returns>
    /// <exception cref="ArgumentException"><paramref name="listenUrl"/> names no virtual machine socket.</exception>
    /// <exception cref="ListenerBindException">
    /// The socket family does not exist on this platform or machine, the service is not registered or the
    /// address is in use, or the operating system refused the bind. Nothing stays bound.
    /// </exception>
    public static ValueTask<VmSocketConnectionListener> StartAsync(
        ListenUrl listenUrl, ServerTlsSettings? tlsSettings, CancellationToken cancellationToken, TimeProvider? timeProvider = null) =>
        StartAsync(
            listenUrl, tlsSettings, cancellationToken, timeProvider, OperatingSystem.IsWindows(), OperatingSystem.IsLinux(), CreateListeningSocket);

    // The seams: the platform, and how the listening socket is made, so the fast tests reach every arm anywhere.
    internal static ValueTask<VmSocketConnectionListener> StartAsync(
        ListenUrl listenUrl,
        ServerTlsSettings? tlsSettings,
        CancellationToken cancellationToken,
        TimeProvider? timeProvider,
        bool isWindows,
        bool isLinux,
        Func<VmSocketAddress, Socket> createListeningSocket)
    {
        ArgumentNullException.ThrowIfNull(listenUrl);
        var address = listenUrl.VmSocket
            ?? throw new ArgumentException("The listen URL names no virtual machine socket.", nameof(listenUrl));
        cancellationToken.ThrowIfCancellationRequested();

        if (VmSocketBindRules.FindRefusalBeforeBinding(address, isWindows, isLinux) is { } refusal)
        {
            throw new ListenerBindException(listenUrl, null, refusal, null);
        }

        Socket socket;

        try
        {
            socket = createListeningSocket(address);
        }
        catch (SocketException exception)
        {
            throw new ListenerBindException(
                listenUrl, null, VmSocketBindRules.ClassifyFailure(address.Family, exception.SocketErrorCode), exception);
        }

        return ValueTask.FromResult(new VmSocketConnectionListener(listenUrl, address, socket, tlsSettings, timeProvider ?? TimeProvider.System));
    }

    /// <inheritdoc/>
    public void ReportDroppedConnectionsTo(Action<string> report)
    {
        ArgumentNullException.ThrowIfNull(report);
        acceptRace.ReportDropped = report;
    }

    // The report the listener was given, so the fast tests can see it reached the accepts.
    internal Action<string> DroppedConnectionReport => acceptRace.ReportDropped;

    /// <inheritdoc/>
    /// <exception cref="ObjectDisposedException">The listener was disposed.</exception>
    /// <exception cref="IOException">
    /// The listening socket failed. An accept that failed for one client only is absorbed, and the
    /// listener accepts again (ADR-0022).
    /// </exception>
    public async ValueTask<IConnection> AcceptAsync(CancellationToken cancellationToken)
    {
        while (true)
        {
            var accepted = await acceptRace.AcceptNextAsync(cancellationToken);
            var peer = Describe(readRemoteEndPoint(accepted));

            if (VmSocketBindRules.AdmitsPeer(address, peer))
            {
                return new StreamConnection(
                    new NetworkStream(accepted, ownsSocket: true),
                    localEndPoint,
                    peer!,
                    new SocketTransportControl(accepted),
                    tlsHandshake,
                    timeProvider);
            }

            reportRefusedPeer?.Invoke(peer, peer is null ? PeerRefusedEvent.PeerUnreadable : PeerRefusedEvent.WrongVirtualMachine);
            accepted.Dispose();
        }
    }

    // The seam for how an accepted socket's peer is read, so the fast tests give it a virtual machine peer
    // (a loopback socket only has an IP address) or one that cannot be read.
    internal void ReadPeersWith(Func<Socket, EndPoint?> read) => readRemoteEndPoint = read;

    /// <summary>
    /// Stops listening and closes the listening socket. Connections already accepted are unaffected.
    /// Calling it twice is harmless.
    /// </summary>
    /// <returns>A task that completes once the socket is closed.</returns>
    public ValueTask DisposeAsync()
    {
        var stopping = acceptRace.StopAsync();
        listeningSocket.Dispose();

        return new ValueTask(stopping);
    }

    // Creates the raw-family socket, binds it through the hand-built endpoint, and listens. A failure
    // disposes the socket. This is the only place the raw families are constructed (ADR-0218, decision 4 and amendment 2).
    private static Socket CreateListeningSocket(VmSocketAddress address) => CreateListeningSocket(address, VsockSocketFactory.Create);

    // The seam makeVsockSocket is how a vsock is made, so the fast tests reach the vsock arm on any platform.
    internal static Socket CreateListeningSocket(VmSocketAddress address, Func<Socket> makeVsockSocket)
    {
        var nativeFamily = VmSocketBindRules.NativeFamilyOf(address.Family);

        // A vsock is made by the C library: the .NET constructor refuses AF_VSOCK (ADR-0218, amendment 2).
        var isVsock = address.Family == VmSocketFamily.Vsock;
        var socket = isVsock
            ? makeVsockSocket()
            : new Socket((AddressFamily)nativeFamily, SocketType.Stream, VmSocketBindRules.ProtocolOf(address.Family));

        return BindAndListen(socket, new VmSocketEndPoint(address, nativeFamily, hidesFamilyFromSocket: isVsock));
    }

    // Binds and listens; a failure disposes the socket and is rethrown.
    internal static Socket BindAndListen(Socket socket, EndPoint endPoint)
    {
        try
        {
            socket.Bind(endPoint);
            socket.Listen();

            return socket;
        }
        catch
        {
            socket.Dispose();
            throw;
        }
    }

    // A virtual machine endpoint becomes the peer the exchange context names; any other is kept as it is.
    internal static EndPoint? Describe(EndPoint? endPoint) =>
        endPoint is VmSocketEndPoint vmSocketEndPoint ? vmSocketEndPoint.ToPeer() : endPoint;

    // Reads Socket.RemoteEndPoint; a client gone before it could be read is null, and is closed.
    private static EndPoint? RemoteEndPointOf(Socket socket) =>
        AcceptedSocketReading.RemoteEndPointOrNull(socket, static accepted => accepted.RemoteEndPoint);

    internal static void ReleaseSocket(Socket socket) => socket.Dispose();

    private Task<Socket> AcceptFromSocketAsync(int index, CancellationToken cancellationToken) =>
        listeningSocket.AcceptAsync(cancellationToken).AsTask();
}
