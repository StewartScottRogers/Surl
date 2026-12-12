using System.Net;
using System.Net.Sockets;
using Surl.Protocol.Abstractions;

namespace Surl.Networking;

/// <summary>
/// The decisions behind a virtual machine socket listener (ADR-0218, decisions 3, 4, 5 and 6), kept
/// apart from the socket so the fast tests cover every platform's arm: the numeric families and the
/// protocol, what is refused before a socket is made, how a failed bind is named, and which peers
/// are let in.
/// </summary>
public static class VmSocketBindRules
{
    /// <summary>
    /// <c>AF_HYPERV</c>, the Hyper-V socket address family on Windows (ws2def.h: <c>#define AF_HYPERV 34</c>).
    /// </summary>
    public const int HyperVAddressFamily = 34;

    /// <summary>
    /// <c>AF_VSOCK</c>, the vsock address family on Linux (<c>linux/socket.h</c>: <c>#define AF_VSOCK 40</c>).
    /// </summary>
    public const int VsockAddressFamily = 40;

    /// <summary>
    /// <c>HV_PROTOCOL_RAW</c>, the only protocol a Hyper-V socket takes (hvsocket.h: <c>#define HV_PROTOCOL_RAW 1</c>).
    /// </summary>
    public const int HyperVRawProtocol = 1;

    /// <summary>
    /// The numeric address family of <paramref name="family"/>.
    /// </summary>
    /// <param name="family">The kind of virtual machine socket.</param>
    /// <returns><see cref="HyperVAddressFamily"/> or <see cref="VsockAddressFamily"/>.</returns>
    public static int NativeFamilyOf(VmSocketFamily family) =>
        family == VmSocketFamily.HyperV ? HyperVAddressFamily : VsockAddressFamily;

    /// <summary>
    /// The protocol the socket of <paramref name="family"/> is created with: <see cref="HyperVRawProtocol"/> for
    /// Hyper-V, <see cref="ProtocolType.Unspecified"/> for a vsock (ADR-0218, decision 4).
    /// </summary>
    /// <param name="family">The kind of virtual machine socket.</param>
    /// <returns>The protocol.</returns>
    public static ProtocolType ProtocolOf(VmSocketFamily family) =>
        family == VmSocketFamily.HyperV ? (ProtocolType)HyperVRawProtocol : ProtocolType.Unspecified;

    /// <summary>
    /// Finds why <paramref name="address"/> cannot be bound on this platform (ADR-0218, decision 3): a
    /// Hyper-V socket off Windows, or a vsock off Linux.
    /// </summary>
    /// <param name="address">The endpoint to bind.</param>
    /// <param name="isWindows">Whether the platform is Windows.</param>
    /// <param name="isLinux">Whether the platform is Linux.</param>
    /// <returns><see cref="ListenerBindFailure.VmSocketUnsupported"/> when the platform has no such socket, otherwise <see langword="null"/>.</returns>
    public static ListenerBindFailure? FindRefusalBeforeBinding(VmSocketAddress address, bool isWindows, bool isLinux)
    {
        ArgumentNullException.ThrowIfNull(address);

        var platformHasTheFamily = address.Family == VmSocketFamily.HyperV ? isWindows : isLinux;

        return platformHasTheFamily ? null : ListenerBindFailure.VmSocketUnsupported;
    }

    /// <summary>
    /// Names why creating or binding the socket failed (ADR-0218, decisions 3 and 5): the address is in
    /// use, the machine has no such family, or - for Hyper-V, whatever the system's exact error - the
    /// service is not registered or the caller may not use it.
    /// </summary>
    /// <param name="family">The kind of virtual machine socket.</param>
    /// <param name="socketError">The error the socket call reported.</param>
    /// <returns>The failure the bind is refused with.</returns>
    public static ListenerBindFailure ClassifyFailure(VmSocketFamily family, SocketError socketError)
    {
        if (socketError == SocketError.AddressAlreadyInUse)
        {
            return ListenerBindFailure.AddressInUse;
        }

        if (socketError is SocketError.AddressFamilyNotSupported or SocketError.ProtocolFamilyNotSupported
            or SocketError.SocketNotSupported or SocketError.ProtocolNotSupported)
        {
            return ListenerBindFailure.VmSocketFamilyUnavailable;
        }

        return family == VmSocketFamily.HyperV
            ? ListenerBindFailure.VmSocketServiceNotRegistered
            : BindFailureClassifier.Classify(socketError);
    }

    /// <summary>
    /// Whether <paramref name="address"/> names one particular VM, not a wildcard (ADR-0218, decision 6):
    /// a Hyper-V endpoint whose VM id is none of <c>any</c>, <c>children</c>, <c>parent</c> and <c>loopback</c>.
    /// </summary>
    /// <param name="address">The endpoint being listened on.</param>
    /// <returns><see langword="true"/> when only that VM may connect.</returns>
    public static bool NamesOneVm(VmSocketAddress address)
    {
        ArgumentNullException.ThrowIfNull(address);

        return address.Family == VmSocketFamily.HyperV
            && address.VmId != VmSocketAddress.AnyVmId
            && address.VmId != VmSocketAddress.ChildrenVmId
            && address.VmId != VmSocketAddress.ParentVmId
            && address.VmId != VmSocketAddress.LoopbackVmId;
    }

    /// <summary>
    /// The endpoint as bound (ADR-0218, decision 8): a vsock asked to bind port <c>*</c> takes the port the system
    /// chose, read from <paramref name="local"/>; every other endpoint is as asked, since nothing else is chosen by the system.
    /// </summary>
    /// <param name="requested">The endpoint the listen URL asked for.</param>
    /// <param name="local">The listening socket's local endpoint, <see langword="null"/> when none was reported.</param>
    /// <returns>The endpoint with its port resolved.</returns>
    public static VmSocketAddress ResolveBound(VmSocketAddress requested, EndPoint? local)
    {
        ArgumentNullException.ThrowIfNull(requested);

        return requested.AsksForAnyPort && local is VmSocketPeer { Family: VmSocketFamily.Vsock } chosen
            ? VmSocketAddress.ForVsock(requested.Cid, chosen.Port)
            : requested;
    }

    /// <summary>
    /// Whether a connection from <paramref name="peer"/> is kept (ADR-0218, decision 6). When the endpoint
    /// names one VM, only that VM's connections are, and a peer that cannot be read is closed; otherwise
    /// the operating system's own matching has decided and every connection that can be read is kept.
    /// </summary>
    /// <param name="address">The endpoint being listened on.</param>
    /// <param name="peer">The accepted connection's remote endpoint, <see langword="null"/> when it could not be read.</param>
    /// <returns><see langword="true"/> to serve the connection, <see langword="false"/> to close it unanswered.</returns>
    public static bool AdmitsPeer(VmSocketAddress address, EndPoint? peer)
    {
        ArgumentNullException.ThrowIfNull(address);

        return NamesOneVm(address)
            ? peer is VmSocketPeer { VmId: var vmId } && vmId == address.VmId
            : peer is not null;
    }
}
