using System.Net;
using System.Net.Sockets;

namespace Surl.Protocol.Abstractions;

[TestClass]
public sealed class VmSocketPeerTests
{
    [TestMethod]
    public void ForVsock_KeepsTheAddressAndHasNoIpAddress()
    {
        EndPoint peer = VmSocketPeer.ForVsock(3, 1024);

        var vsock = (VmSocketPeer)peer;
        Assert.AreEqual(VmSocketFamily.Vsock, vsock.Family);
        Assert.AreEqual(3u, vsock.Cid);
        Assert.AreEqual(1024u, vsock.Port);
        Assert.AreEqual(Guid.Empty, vsock.VmId);
        Assert.AreEqual(Guid.Empty, vsock.ServiceId);
        Assert.AreEqual(AddressFamily.Unspecified, peer.AddressFamily);
        Assert.IsNotInstanceOfType<IPEndPoint>(peer);
    }

    [TestMethod]
    public void ForHyperV_KeepsTheAddress()
    {
        var vmId = Guid.Parse("11111111-2222-3333-4444-555555555555");
        var serviceId = VmSocketAddress.ServiceIdForPort(2761);

        var peer = VmSocketPeer.ForHyperV(vmId, serviceId);

        Assert.AreEqual(VmSocketFamily.HyperV, peer.Family);
        Assert.AreEqual(vmId, peer.VmId);
        Assert.AreEqual(serviceId, peer.ServiceId);
        Assert.AreEqual(0u, peer.Cid);
        Assert.AreEqual(0u, peer.Port);
    }

    [TestMethod]
    public void ToString_Vsock_IsVsockCidAndPort()
    {
        Assert.AreEqual("vsock:3:1024", VmSocketPeer.ForVsock(3, 1024).ToString());
    }

    [TestMethod]
    public void ToString_HyperV_IsHypervVmIdAndServiceId()
    {
        var peer = VmSocketPeer.ForHyperV(
            Guid.Parse("11111111-2222-3333-4444-555555555555"),
            VmSocketAddress.ServiceIdForPort(2761));

        Assert.AreEqual(
            "hyperv:11111111-2222-3333-4444-555555555555:00000ac9-facb-11e6-bd58-64006a7986d3",
            peer.ToString());
    }
}
