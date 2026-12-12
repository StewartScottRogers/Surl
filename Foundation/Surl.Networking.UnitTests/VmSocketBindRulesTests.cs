using System.Net;
using System.Net.Sockets;
using Surl.Protocol.Abstractions;

namespace Surl.Networking;

[TestClass]
public sealed class VmSocketBindRulesTests
{
    private static readonly VmSocketAddress HyperV =
        VmSocketAddress.ForHyperV(VmSocketAddress.ChildrenVmId, VmSocketAddress.ServiceIdForPort(1));

    private static readonly VmSocketAddress Vsock = VmSocketAddress.ForVsock(VmSocketAddress.LocalCid, 1);

    [TestMethod]
    public void Constants_AreTheDocumentedNumbers()
    {
        Assert.AreEqual(34, VmSocketBindRules.NativeFamilyOf(VmSocketFamily.HyperV));
        Assert.AreEqual(40, VmSocketBindRules.NativeFamilyOf(VmSocketFamily.Vsock));
        Assert.AreEqual((ProtocolType)1, VmSocketBindRules.ProtocolOf(VmSocketFamily.HyperV));
        Assert.AreEqual(ProtocolType.Unspecified, VmSocketBindRules.ProtocolOf(VmSocketFamily.Vsock));
    }

    [TestMethod]
    [DataRow(true, false, true, false)]
    [DataRow(false, true, false, true)]
    [DataRow(false, false, false, false)]
    [DataRow(true, true, true, true)]
    public void FindRefusalBeforeBinding_IsUnsupportedWhereTheFamilyDoesNotExist(
        bool isWindows, bool isLinux, bool hyperVBinds, bool vsockBinds)
    {
        Assert.AreEqual(hyperVBinds, VmSocketBindRules.FindRefusalBeforeBinding(HyperV, isWindows, isLinux) is null);
        Assert.AreEqual(vsockBinds, VmSocketBindRules.FindRefusalBeforeBinding(Vsock, isWindows, isLinux) is null);
        Assert.AreEqual(
            hyperVBinds ? null : ListenerBindFailure.VmSocketUnsupported,
            VmSocketBindRules.FindRefusalBeforeBinding(HyperV, isWindows, isLinux));
    }

    [TestMethod]
    public void FindRefusalBeforeBinding_NoAddress_IsRefused()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => VmSocketBindRules.FindRefusalBeforeBinding(null!, true, true));
    }

    [TestMethod]
    [DataRow(SocketError.AddressAlreadyInUse, ListenerBindFailure.AddressInUse, ListenerBindFailure.AddressInUse)]
    [DataRow(SocketError.AddressFamilyNotSupported, ListenerBindFailure.VmSocketFamilyUnavailable, ListenerBindFailure.VmSocketFamilyUnavailable)]
    [DataRow(SocketError.ProtocolFamilyNotSupported, ListenerBindFailure.VmSocketFamilyUnavailable, ListenerBindFailure.VmSocketFamilyUnavailable)]
    [DataRow(SocketError.SocketNotSupported, ListenerBindFailure.VmSocketFamilyUnavailable, ListenerBindFailure.VmSocketFamilyUnavailable)]
    [DataRow(SocketError.ProtocolNotSupported, ListenerBindFailure.VmSocketFamilyUnavailable, ListenerBindFailure.VmSocketFamilyUnavailable)]
    [DataRow(SocketError.AccessDenied, ListenerBindFailure.VmSocketServiceNotRegistered, ListenerBindFailure.PermissionDenied)]
    [DataRow(SocketError.AddressNotAvailable, ListenerBindFailure.VmSocketServiceNotRegistered, ListenerBindFailure.AddressNotAvailable)]
    [DataRow(SocketError.Fault, ListenerBindFailure.VmSocketServiceNotRegistered, ListenerBindFailure.Other)]
    public void ClassifyFailure_NamesTheFailureByFamily(SocketError error, ListenerBindFailure hyperV, ListenerBindFailure vsock)
    {
        Assert.AreEqual(hyperV, VmSocketBindRules.ClassifyFailure(VmSocketFamily.HyperV, error));
        Assert.AreEqual(vsock, VmSocketBindRules.ClassifyFailure(VmSocketFamily.Vsock, error));
    }

    [TestMethod]
    public void NamesOneVm_OnlyASpecificHyperVGuid()
    {
        var service = VmSocketAddress.ServiceIdForPort(1);

        Assert.IsTrue(VmSocketBindRules.NamesOneVm(VmSocketAddress.ForHyperV(Guid.NewGuid(), service)));
        Assert.IsFalse(VmSocketBindRules.NamesOneVm(VmSocketAddress.ForHyperV(VmSocketAddress.AnyVmId, service)));
        Assert.IsFalse(VmSocketBindRules.NamesOneVm(VmSocketAddress.ForHyperV(VmSocketAddress.ChildrenVmId, service)));
        Assert.IsFalse(VmSocketBindRules.NamesOneVm(VmSocketAddress.ForHyperV(VmSocketAddress.ParentVmId, service)));
        Assert.IsFalse(VmSocketBindRules.NamesOneVm(VmSocketAddress.ForHyperV(VmSocketAddress.LoopbackVmId, service)));
        Assert.IsFalse(VmSocketBindRules.NamesOneVm(Vsock));
        Assert.ThrowsExactly<ArgumentNullException>(() => VmSocketBindRules.NamesOneVm(null!));
    }

    [TestMethod]
    public void AdmitsPeer_SpecificVm_AdmitsOnlyThatVm()
    {
        var vm = Guid.NewGuid();
        var address = VmSocketAddress.ForHyperV(vm, VmSocketAddress.ServiceIdForPort(1));

        Assert.IsTrue(VmSocketBindRules.AdmitsPeer(address, VmSocketPeer.ForHyperV(vm, Guid.NewGuid())));
        Assert.IsFalse(VmSocketBindRules.AdmitsPeer(address, VmSocketPeer.ForHyperV(Guid.NewGuid(), Guid.NewGuid())));
        Assert.IsFalse(VmSocketBindRules.AdmitsPeer(address, VmSocketPeer.ForVsock(3, 4)));
        Assert.IsFalse(VmSocketBindRules.AdmitsPeer(address, new IPEndPoint(IPAddress.Loopback, 1)));
        Assert.IsFalse(VmSocketBindRules.AdmitsPeer(address, null));
    }

    [TestMethod]
    public void AdmitsPeer_Wildcard_AdmitsAnyPeerThatCouldBeRead()
    {
        Assert.IsTrue(VmSocketBindRules.AdmitsPeer(HyperV, VmSocketPeer.ForHyperV(Guid.NewGuid(), Guid.NewGuid())));
        Assert.IsTrue(VmSocketBindRules.AdmitsPeer(Vsock, VmSocketPeer.ForVsock(7, 8)));
        Assert.IsFalse(VmSocketBindRules.AdmitsPeer(Vsock, null));
        Assert.ThrowsExactly<ArgumentNullException>(() => VmSocketBindRules.AdmitsPeer(null!, null));
    }

    [TestMethod]
    public void ResolveBound_AnyPortWithTheChosenPort_KeepsTheContextIdAndTakesThePort()
    {
        var requested = VmSocketAddress.ForVsock(VmSocketAddress.LocalCid, VmSocketAddress.AnyPort);

        var bound = VmSocketBindRules.ResolveBound(requested, VmSocketPeer.ForVsock(1, 40001));

        Assert.AreEqual(VmSocketAddress.ForVsock(VmSocketAddress.LocalCid, 40001), bound);
    }

    [TestMethod]
    public void ResolveBound_AnythingElse_IsAsAsked()
    {
        var anyPort = VmSocketAddress.ForVsock(VmSocketAddress.LocalCid, VmSocketAddress.AnyPort);

        Assert.AreSame(anyPort, VmSocketBindRules.ResolveBound(anyPort, null));
        Assert.AreSame(anyPort, VmSocketBindRules.ResolveBound(anyPort, VmSocketPeer.ForHyperV(Guid.NewGuid(), Guid.NewGuid())));
        Assert.AreSame(Vsock, VmSocketBindRules.ResolveBound(Vsock, VmSocketPeer.ForVsock(1, 9)));
        Assert.AreSame(HyperV, VmSocketBindRules.ResolveBound(HyperV, null));
        Assert.ThrowsExactly<ArgumentNullException>(() => VmSocketBindRules.ResolveBound(null!, null));
    }
}
