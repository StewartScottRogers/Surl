using System.Buffers.Binary;
using System.Net;
using System.Net.Sockets;
using Surl.Protocol.Abstractions;

namespace Surl.Networking;

/// <summary>
/// A virtual machine socket address written and read as the operating system's own structure
/// (ADR-0218, decision 4): <c>SOCKADDR_HV</c> for a Hyper-V socket and <c>sockaddr_vm</c> for a vsock.
/// .NET has no endpoint class for either family, so <see cref="Socket.Bind(EndPoint)"/> is given this
/// one, which serializes to the bytes the system expects and reads back the bytes it reports.
/// </summary>
/// <remarks>
/// <para>
/// <c>SOCKADDR_HV</c>, 36 bytes: the family (2 bytes), a reserved value (2 bytes, 0), the VM id GUID
/// (16 bytes) and the service id GUID (16 bytes), each GUID in <see cref="Guid.ToByteArray()"/> order,
/// which is the Windows GUID memory layout. <c>sockaddr_vm</c>, 16 bytes: the family (2 bytes), a
/// reserved value (2 bytes, 0), the port (4 bytes), the context id (4 bytes) and 4 bytes of zero.
/// Every number is written little-endian, the byte order of every processor .NET 10 supports on
/// Windows, Linux and macOS.
/// </para>
/// <para>
/// The numeric family is a value of the instance, not looked up, so the byte layout is the same on
/// every platform and the fast tests pin it without a virtual machine.
/// </para>
/// </remarks>
internal sealed class VmSocketEndPoint : EndPoint
{
    /// <summary>
    /// The size of <c>SOCKADDR_HV</c>: 2 + 2 + 16 + 16 bytes.
    /// </summary>
    public const int HyperVAddressBytes = 36;

    /// <summary>
    /// The size of <c>sockaddr_vm</c>: 2 + 2 + 4 + 4 + 4 bytes.
    /// </summary>
    public const int VsockAddressBytes = 16;

    private const int VmIdOffset = 4;
    private const int ServiceIdOffset = 20;
    private const int VsockPortOffset = 4;
    private const int VsockCidOffset = 8;

    private readonly VmSocketFamily family;
    private readonly int nativeFamily;
    private readonly bool hidesFamilyFromSocket;
    private readonly Guid vmId;
    private readonly Guid serviceId;
    private readonly uint cid;
    private readonly uint port;

    /// <summary>
    /// Creates the endpoint of <paramref name="address"/> in <paramref name="nativeFamily"/>.
    /// </summary>
    /// <param name="address">The address to write.</param>
    /// <param name="nativeFamily">The numeric address family the structure carries.</param>
    /// <param name="hidesFamilyFromSocket">
    /// Whether <see cref="AddressFamily"/> reports <see cref="System.Net.Sockets.AddressFamily.Unknown"/> instead of
    /// <paramref name="nativeFamily"/>: true for a Linux vsock, whose family the .NET native shim cannot convert, so a
    /// <see cref="Socket"/> asked to build a <see cref="SocketAddress"/> of it (to read its local or remote endpoint)
    /// would throw. The bytes still carry <paramref name="nativeFamily"/> (ADR-0218, amendment 2).
    /// </param>
    public VmSocketEndPoint(VmSocketAddress address, int nativeFamily, bool hidesFamilyFromSocket = false)
        : this(address.Family, nativeFamily, hidesFamilyFromSocket, address.VmId, address.ServiceId, address.Cid, address.Port)
    {
    }

    private VmSocketEndPoint(
        VmSocketFamily family, int nativeFamily, bool hidesFamilyFromSocket, Guid vmId, Guid serviceId, uint cid, uint port)
    {
        this.family = family;
        this.nativeFamily = nativeFamily;
        this.hidesFamilyFromSocket = hidesFamilyFromSocket;
        this.vmId = vmId;
        this.serviceId = serviceId;
        this.cid = cid;
        this.port = port;
    }

    /// <summary>
    /// The numeric family the structure carries, as an <see cref="System.Net.Sockets.AddressFamily"/>, or
    /// <see cref="System.Net.Sockets.AddressFamily.Unknown"/> when the endpoint hides it from the socket.
    /// </summary>
    public override AddressFamily AddressFamily =>
        hidesFamilyFromSocket ? System.Net.Sockets.AddressFamily.Unknown : (AddressFamily)nativeFamily;

    /// <summary>
    /// How many bytes the structure takes.
    /// </summary>
    public int SizeInBytes => family == VmSocketFamily.HyperV ? HyperVAddressBytes : VsockAddressBytes;

    /// <summary>
    /// The address as the system's structure.
    /// </summary>
    /// <returns>The serialized address, <see cref="SizeInBytes"/> long.</returns>
    public override SocketAddress Serialize()
    {
        // Every byte, the family too, is written below, so the family given here is only a placeholder.
        var socketAddress = new SocketAddress(System.Net.Sockets.AddressFamily.Unspecified, SizeInBytes);
        WriteTo(socketAddress.Buffer.Span);

        return socketAddress;
    }

    /// <summary>
    /// Reads an address the system reports, as an endpoint of the same family.
    /// </summary>
    /// <param name="socketAddress">The structure the system wrote.</param>
    /// <returns>The endpoint.</returns>
    /// <exception cref="ArgumentException"><paramref name="socketAddress"/> is shorter than the structure.</exception>
    public override EndPoint Create(SocketAddress socketAddress)
    {
        ArgumentNullException.ThrowIfNull(socketAddress);

        if (socketAddress.Size < SizeInBytes)
        {
            throw new ArgumentException($"A {family} socket address is {SizeInBytes} bytes, not {socketAddress.Size}.", nameof(socketAddress));
        }

        var bytes = socketAddress.Buffer.Span;

        return family == VmSocketFamily.HyperV
            ? new VmSocketEndPoint(
                family, nativeFamily, hidesFamilyFromSocket, new Guid(bytes.Slice(VmIdOffset, 16)), new Guid(bytes.Slice(ServiceIdOffset, 16)), 0, 0)
            : new VmSocketEndPoint(
                family,
                nativeFamily,
                hidesFamilyFromSocket,
                Guid.Empty,
                Guid.Empty,
                BinaryPrimitives.ReadUInt32LittleEndian(bytes[VsockCidOffset..]),
                BinaryPrimitives.ReadUInt32LittleEndian(bytes[VsockPortOffset..]));
    }

    /// <summary>
    /// Writes the structure into <paramref name="destination"/>, which is <see cref="SizeInBytes"/> long or longer;
    /// bytes past the structure are zeroed.
    /// </summary>
    /// <param name="destination">Where to write.</param>
    public void WriteTo(Span<byte> destination)
    {
        destination.Clear();
        BinaryPrimitives.WriteUInt16LittleEndian(destination, (ushort)nativeFamily);

        if (family == VmSocketFamily.HyperV)
        {
            vmId.TryWriteBytes(destination.Slice(VmIdOffset, 16));
            serviceId.TryWriteBytes(destination.Slice(ServiceIdOffset, 16));
        }
        else
        {
            BinaryPrimitives.WriteUInt32LittleEndian(destination[VsockPortOffset..], port);
            BinaryPrimitives.WriteUInt32LittleEndian(destination[VsockCidOffset..], cid);
        }
    }

    /// <summary>
    /// The endpoint as the peer address the exchange context carries.
    /// </summary>
    /// <returns>A <see cref="VmSocketPeer"/> naming the same address.</returns>
    public VmSocketPeer ToPeer() => family == VmSocketFamily.HyperV
        ? VmSocketPeer.ForHyperV(vmId, serviceId)
        : VmSocketPeer.ForVsock(cid, port);

    /// <summary>
    /// The address in the same words as <see cref="VmSocketPeer"/>.
    /// </summary>
    /// <returns>The address.</returns>
    public override string ToString() => ToPeer().ToString();
}
