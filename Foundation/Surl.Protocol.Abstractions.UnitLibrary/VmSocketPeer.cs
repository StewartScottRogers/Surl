using System.Globalization;
using System.Net;
using System.Net.Sockets;

namespace Surl.Protocol.Abstractions;

/// <summary>
/// The remote endpoint of a virtual machine socket connection (ADR-0218, decision 8): the peer's
/// own address, a vsock context id and port or a Hyper-V VM id and service id. It has no IP
/// address, so code that needs one finds no <see cref="IPEndPoint"/>.
/// </summary>
public sealed class VmSocketPeer : EndPoint
{
    private VmSocketPeer(VmSocketFamily family, Guid vmId, Guid serviceId, uint cid, uint port)
    {
        Family = family;
        VmId = vmId;
        ServiceId = serviceId;
        Cid = cid;
        Port = port;
    }

    /// <summary>
    /// Which kind of socket the client came in on.
    /// </summary>
    public VmSocketFamily Family { get; }

    /// <summary>
    /// The client's VM id for a Hyper-V socket; <see cref="Guid.Empty"/> for a vsock.
    /// </summary>
    public Guid VmId { get; }

    /// <summary>
    /// The client's service id for a Hyper-V socket; <see cref="Guid.Empty"/> for a vsock.
    /// </summary>
    public Guid ServiceId { get; }

    /// <summary>
    /// The client's context id for a vsock; 0 for a Hyper-V socket.
    /// </summary>
    public uint Cid { get; }

    /// <summary>
    /// The client's port for a vsock; 0 for a Hyper-V socket.
    /// </summary>
    public uint Port { get; }

    /// <summary>
    /// <see cref="AddressFamily.Unspecified"/>: a virtual machine socket has no address family .NET names.
    /// </summary>
    public override AddressFamily AddressFamily => AddressFamily.Unspecified;

    /// <summary>
    /// Creates the peer of a vsock client.
    /// </summary>
    /// <param name="cid">The client's context id.</param>
    /// <param name="port">The client's port.</param>
    /// <returns>The peer.</returns>
    public static VmSocketPeer ForVsock(uint cid, uint port) =>
        new(VmSocketFamily.Vsock, Guid.Empty, Guid.Empty, cid, port);

    /// <summary>
    /// Creates the peer of a Hyper-V client.
    /// </summary>
    /// <param name="vmId">The client's VM id.</param>
    /// <param name="serviceId">The client's service id.</param>
    /// <returns>The peer.</returns>
    public static VmSocketPeer ForHyperV(Guid vmId, Guid serviceId) =>
        new(VmSocketFamily.HyperV, vmId, serviceId, 0, 0);

    /// <summary>
    /// Returns the peer's own address, <c>vsock:&lt;cid&gt;:&lt;port&gt;</c> or <c>hyperv:&lt;vm id&gt;:&lt;service id&gt;</c>.
    /// </summary>
    /// <returns>The address, with every number decimal and every GUID in the <c>D</c> form.</returns>
    public override string ToString() => Family == VmSocketFamily.HyperV
        ? $"hyperv:{VmId:D}:{ServiceId:D}"
        : $"vsock:{Cid.ToString(CultureInfo.InvariantCulture)}:{Port.ToString(CultureInfo.InvariantCulture)}";
}
