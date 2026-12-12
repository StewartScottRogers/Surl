namespace Surl.Protocol.Abstractions;

[TestClass]
public sealed class VmSocketAddressTests
{
    private const string AGuid = "11111111-2222-3333-4444-555555555555";

    [TestMethod]
    [DataRow("vsock:local:5000", 1u, 5000u, "vsock:local:5000", "vsock://local:5000")]
    [DataRow("VSOCK:HOST:80", 2u, 80u, "vsock:host:80", "vsock://host:80")]
    [DataRow("vsock:any:*", 4294967295u, 4294967295u, "vsock:any:*", "vsock://any:*")]
    [DataRow("vsock:3:0", 3u, 0u, "vsock:3:0", "vsock://3:0")]
    [DataRow("vsock:4294967295:4294967295", 4294967295u, 4294967295u, "vsock:any:*", "vsock://any:*")]
    public void TryParse_Vsock_IsReadAndPrinted(string text, uint cid, uint port, string expectedText, string expectedUrl)
    {
        Assert.IsTrue(VmSocketAddress.TryParse(text, out var address, out var reason));

        Assert.IsNull(reason);
        Assert.AreEqual(VmSocketFamily.Vsock, address.Family);
        Assert.AreEqual(cid, address.Cid);
        Assert.AreEqual(port, address.Port);
        Assert.AreEqual(Guid.Empty, address.VmId);
        Assert.AreEqual(expectedText, address.VmSocketText);
        Assert.AreEqual(expectedUrl, address.VmSocketUrl);
        Assert.IsTrue(VmSocketAddress.TryParse(address.VmSocketText, out var again, out _));
        Assert.AreEqual(address, again);
    }

    [TestMethod]
    [DataRow("hyperv:children:2761", "90db8b89-0d35-4f79-8ce9-49ea0ac8b7cd", "00000ac9-facb-11e6-bd58-64006a7986d3", "children")]
    [DataRow("HyperV:Parent:" + AGuid, "a42e7cda-d03f-480c-9cc2-a4de20abb878", AGuid, "parent")]
    [DataRow("hyperv:loopback:0", "e0e16197-dd56-4a10-9195-5ee7a155a838", "00000000-facb-11e6-bd58-64006a7986d3", "loopback")]
    [DataRow("hyperv:any:" + AGuid, "00000000-0000-0000-0000-000000000000", AGuid, "any")]
    [DataRow("hyperv:" + AGuid + ":4294967295", AGuid, "ffffffff-facb-11e6-bd58-64006a7986d3", AGuid)]
    public void TryParse_HyperV_IsReadAndPrinted(string text, string vmId, string serviceId, string vmText)
    {
        Assert.IsTrue(VmSocketAddress.TryParse(text, out var address, out var reason));

        Assert.IsNull(reason);
        Assert.AreEqual(VmSocketFamily.HyperV, address.Family);
        Assert.AreEqual(Guid.Parse(vmId), address.VmId);
        Assert.AreEqual(Guid.Parse(serviceId), address.ServiceId);
        Assert.AreEqual(0u, address.Cid);
        Assert.AreEqual(0u, address.Port);
        Assert.AreEqual($"hyperv:{vmText}:{serviceId}", address.VmSocketText);
        Assert.AreEqual($"hyperv://{vmText}/{serviceId}", address.VmSocketUrl);
        Assert.IsTrue(VmSocketAddress.TryParse(address.VmSocketText, out var again, out _));
        Assert.AreEqual(address, again);
    }

    [TestMethod]
    [DataRow(null, "the endpoint is empty")]
    [DataRow("", "the endpoint is empty")]
    [DataRow("unix:a:b", "the family 'unix' is neither hyperv nor vsock")]
    [DataRow("vsock", "the endpoint is missing a part; write <family>:<first>:<second>")]
    [DataRow("vsock:local", "the endpoint is missing a part; write <family>:<first>:<second>")]
    [DataRow("vsock::5", "the endpoint is missing a part; write <family>:<first>:<second>")]
    [DataRow("vsock:local:", "the endpoint is missing a part; write <family>:<first>:<second>")]
    [DataRow("vsock:local:1:2", "the endpoint has more than three parts; write <family>:<first>:<second>")]
    [DataRow("vsock:0:5", "the context id cannot be 0, the hypervisor")]
    [DataRow("vsock:abc:5", "the context id 'abc' is not local, host, any or a decimal number from 1 to 4294967295")]
    [DataRow("vsock:4294967296:5", "the context id '4294967296' is not local, host, any or a decimal number from 1 to 4294967295")]
    [DataRow("vsock:-1:5", "the context id '-1' is not local, host, any or a decimal number from 1 to 4294967295")]
    [DataRow("vsock:local:x", "the port 'x' is neither * nor a decimal number from 0 to 4294967295")]
    [DataRow("vsock:local:4294967296", "the port '4294967296' is neither * nor a decimal number from 0 to 4294967295")]
    [DataRow("hyperv:nope:5", "the VM 'nope' is not a GUID, children, parent, loopback or any")]
    [DataRow("hyperv:children:*", "the service cannot be '*': a Hyper-V service id must be registered first")]
    [DataRow("hyperv:children:zz", "the service 'zz' is neither a GUID nor a decimal port from 0 to 4294967295")]
    [DataRow("hyperv:children:4294967296", "the service '4294967296' is neither a GUID nor a decimal port from 0 to 4294967295")]
    public void TryParse_Refused_SaysWhy(string? text, string expectedReason)
    {
        Assert.IsFalse(VmSocketAddress.TryParse(text, out var address, out var reason));

        Assert.IsNull(address);
        Assert.AreEqual(expectedReason, reason);
    }

    [TestMethod]
    public void ForVsock_HypervisorCid_Throws()
    {
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => VmSocketAddress.ForVsock(0, 5));
    }

    [TestMethod]
    public void Constants_AreTheValuesTheSpecificationsState()
    {
        Assert.AreEqual(0u, VmSocketAddress.HypervisorCid);
        Assert.AreEqual(1u, VmSocketAddress.LocalCid);
        Assert.AreEqual(2u, VmSocketAddress.HostCid);
        Assert.AreEqual(Guid.Parse("90db8b89-0d35-4f79-8ce9-49ea0ac8b7cd"), VmSocketAddress.ChildrenVmId);
        Assert.AreEqual(Guid.Parse("e0e16197-dd56-4a10-9195-5ee7a155a838"), VmSocketAddress.LoopbackVmId);
        Assert.AreEqual(Guid.Parse("a42e7cda-d03f-480c-9cc2-a4de20abb878"), VmSocketAddress.ParentVmId);
        Assert.AreEqual(Guid.Empty, VmSocketAddress.AnyVmId);
    }

    [TestMethod]
    public void ServiceIdForPort_PutsThePortInTheFirstGroup()
    {
        Assert.AreEqual(Guid.Parse("00000ac9-facb-11e6-bd58-64006a7986d3"), VmSocketAddress.ServiceIdForPort(2761));
        Assert.AreEqual(VmSocketAddress.ServiceTemplateId, VmSocketAddress.ServiceIdForPort(0));
    }

    [TestMethod]
    public void TryGetTemplatePort_TemplateServiceId_ReturnsThePort()
    {
        Assert.IsTrue(VmSocketAddress.TryGetTemplatePort(VmSocketAddress.ServiceIdForPort(2761), out var port));
        Assert.AreEqual(2761u, port);
    }

    [TestMethod]
    public void TryGetTemplatePort_OtherServiceId_ReturnsFalseAndZero()
    {
        Assert.IsFalse(VmSocketAddress.TryGetTemplatePort(Guid.Parse(AGuid), out var port));
        Assert.AreEqual(0u, port);
    }

    [TestMethod]
    [DataRow("hyperv:any:1", true, false)]
    [DataRow("hyperv:children:1", false, false)]
    [DataRow("hyperv:loopback:1", false, true)]
    [DataRow("vsock:any:1", true, false)]
    [DataRow("vsock:host:1", false, false)]
    [DataRow("vsock:local:1", false, true)]
    public void Reach_IsReadFromTheEndpoint(string text, bool everyPartition, bool onlyThisPartition)
    {
        Assert.IsTrue(VmSocketAddress.TryParse(text, out var address, out _));

        Assert.AreEqual(everyPartition, address.AcceptsEveryPartition);
        Assert.AreEqual(onlyThisPartition, address.ReachesOnlyThisPartition);
    }

    [TestMethod]
    [DataRow("vsock:local:*", true)]
    [DataRow("vsock:local:5", false)]
    [DataRow("hyperv:any:4294967295", false)]
    public void AsksForAnyPort_OnlyAVsockStar(string text, bool expected)
    {
        Assert.IsTrue(VmSocketAddress.TryParse(text, out var address, out _));

        Assert.AreEqual(expected, address.AsksForAnyPort);
    }
}
