using System.Net;
using System.Net.Sockets;
using Surl.Protocol.Abstractions;

namespace Surl.Networking;

/// <summary>
/// <see cref="VmSocketEndPoint"/> as bytes (ADR-0218, decision 4): the family number is passed as a value, so
/// every test here holds on every platform.
/// </summary>
[TestClass]
public sealed class VmSocketEndPointTests
{
    private static readonly byte[] ChildrenTemplate2761Bytes =
    [
        0x22, 0x00, 0x00, 0x00,
        0x89, 0x8b, 0xdb, 0x90, 0x35, 0x0d, 0x79, 0x4f, 0x8c, 0xe9, 0x49, 0xea, 0x0a, 0xc8, 0xb7, 0xcd,
        0xc9, 0x0a, 0x00, 0x00, 0xcb, 0xfa, 0xe6, 0x11, 0xbd, 0x58, 0x64, 0x00, 0x6a, 0x79, 0x86, 0xd3,
    ];

    private static readonly byte[] LocalPort5000Bytes =
    [
        0x28, 0x00, 0x00, 0x00, 0x88, 0x13, 0x00, 0x00, 0x01, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00,
    ];

    private static readonly byte[] AnyAnyBytes =
    [
        0x28, 0x00, 0x00, 0x00, 0xff, 0xff, 0xff, 0xff, 0xff, 0xff, 0xff, 0xff, 0x00, 0x00, 0x00, 0x00,
    ];

    private static VmSocketEndPoint ChildrenTemplate2761() =>
        new(VmSocketAddress.ForHyperV(VmSocketAddress.ChildrenVmId, VmSocketAddress.ServiceIdForPort(2761)), 34);

    [TestMethod]
    public void Serialize_HyperV_IsSockaddrHvWithWindowsGuidByteOrder()
    {
        var socketAddress = ChildrenTemplate2761().Serialize();

        Assert.AreEqual(36, socketAddress.Size);
        CollectionAssert.AreEqual(ChildrenTemplate2761Bytes, socketAddress.Buffer.ToArray());
    }

    [TestMethod]
    public void Serialize_VsockLocalPort5000_IsSockaddrVm()
    {
        var socketAddress = new VmSocketEndPoint(VmSocketAddress.ForVsock(VmSocketAddress.LocalCid, 5000), 40).Serialize();

        CollectionAssert.AreEqual(LocalPort5000Bytes, socketAddress.Buffer.ToArray());
    }

    [TestMethod]
    public void Serialize_VsockAnyAny_IsAllOnesPortAndCid()
    {
        var socketAddress = new VmSocketEndPoint(VmSocketAddress.ForVsock(VmSocketAddress.AnyCid, VmSocketAddress.AnyPort), 40).Serialize();

        CollectionAssert.AreEqual(AnyAnyBytes, socketAddress.Buffer.ToArray());
    }

    [TestMethod]
    public void Create_HyperVBytes_ReadsBackTheSameAddress()
    {
        var original = ChildrenTemplate2761();
        var read = (VmSocketEndPoint)original.Create(original.Serialize());

        CollectionAssert.AreEqual(ChildrenTemplate2761Bytes, read.Serialize().Buffer.ToArray());
        Assert.AreEqual(
            $"hyperv:{VmSocketAddress.ChildrenVmId:D}:{VmSocketAddress.ServiceIdForPort(2761):D}", read.ToString());
    }

    [TestMethod]
    public void Create_VsockBytes_ReadsBackTheSameAddress()
    {
        var original = new VmSocketEndPoint(VmSocketAddress.ForVsock(VmSocketAddress.LocalCid, 5000), 40);
        var read = (VmSocketEndPoint)original.Create(original.Serialize());

        CollectionAssert.AreEqual(LocalPort5000Bytes, read.Serialize().Buffer.ToArray());
        Assert.AreEqual("vsock:1:5000", read.ToString());
        Assert.AreEqual(VmSocketFamily.Vsock, read.ToPeer().Family);
    }

    [TestMethod]
    public void Create_AddressLongerThanTheStructure_IsRead()
    {
        var longer = new SocketAddress(AddressFamily.Unspecified, 128);
        ChildrenTemplate2761().WriteTo(longer.Buffer.Span);

        var read = ChildrenTemplate2761().Create(longer);

        Assert.AreEqual(ChildrenTemplate2761().ToString(), read.ToString());
    }

    [TestMethod]
    public void Create_TooShortAddress_IsRefused()
    {
        var endPoint = ChildrenTemplate2761();

        Assert.ThrowsExactly<ArgumentException>(() => endPoint.Create(new SocketAddress(AddressFamily.Unspecified, 16)));
        Assert.ThrowsExactly<ArgumentNullException>(() => endPoint.Create(null!));
    }

    [TestMethod]
    public void WriteTo_LongerBuffer_ZeroesWhatFollowsTheStructure()
    {
        var buffer = new byte[40];
        Array.Fill(buffer, (byte)0xAA);

        ChildrenTemplate2761().WriteTo(buffer);

        CollectionAssert.AreEqual(new byte[4], buffer[36..]);
    }

    [TestMethod]
    public void AddressFamilyAndSize_AreTheOnesGiven()
    {
        var hyperV = ChildrenTemplate2761();
        var vsock = new VmSocketEndPoint(VmSocketAddress.ForVsock(2, 1), 40);

        Assert.AreEqual((AddressFamily)34, hyperV.AddressFamily);
        Assert.AreEqual(36, hyperV.SizeInBytes);
        Assert.AreEqual((AddressFamily)40, vsock.AddressFamily);
        Assert.AreEqual(16, vsock.SizeInBytes);
    }

    [TestMethod]
    public void AddressFamily_WhenHiddenFromTheSocket_IsUnknownAndTheBytesStillCarryTheFamily()
    {
        var hidden = new VmSocketEndPoint(VmSocketAddress.ForVsock(1, 5000), 40, hidesFamilyFromSocket: true);

        Assert.AreEqual(AddressFamily.Unknown, hidden.AddressFamily);
        CollectionAssert.AreEqual(LocalPort5000Bytes, hidden.Serialize().Buffer.ToArray());
    }

    [TestMethod]
    public void Create_KeepsWhetherTheFamilyIsHiddenFromTheSocket()
    {
        var hidden = new VmSocketEndPoint(VmSocketAddress.ForVsock(1, 5000), 40, hidesFamilyFromSocket: true);
        var hyperV = new VmSocketEndPoint(VmSocketAddress.ForHyperV(VmSocketAddress.ChildrenVmId, Guid.NewGuid()), 34, hidesFamilyFromSocket: true);

        Assert.AreEqual(AddressFamily.Unknown, hidden.Create(hidden.Serialize()).AddressFamily);
        Assert.AreEqual(AddressFamily.Unknown, hyperV.Create(hyperV.Serialize()).AddressFamily);
        Assert.AreEqual((AddressFamily)40, new VmSocketEndPoint(VmSocketAddress.ForVsock(1, 5), 40).Create(LocalPort5000Socket()).AddressFamily);
    }

    private static SocketAddress LocalPort5000Socket() =>
        new VmSocketEndPoint(VmSocketAddress.ForVsock(1, 5000), 40).Serialize();
}
