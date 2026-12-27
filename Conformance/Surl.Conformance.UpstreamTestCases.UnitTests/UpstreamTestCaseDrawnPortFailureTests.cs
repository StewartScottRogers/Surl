using System.Net.Sockets;
using Surl.Protocol.Abstractions;

namespace Surl.Conformance.UpstreamTestCases;

[TestClass]
public sealed class UpstreamTestCaseDrawnPortFailureTests
{
    [TestMethod]
    [DataRow(SocketError.AddressAlreadyInUse, true)]
    [DataRow(SocketError.AddressNotAvailable, false)]
    public void IsDrawnPortInUse_ASocketError_IsTrueOnlyForAddressInUse(SocketError error, bool expected) =>
        Assert.AreEqual(expected, UpstreamTestCaseDrawnPortFailure.IsDrawnPortInUse(new SocketException((int)error)));

    [TestMethod]
    [DataRow(ListenerBindFailure.AddressInUse, true)]
    [DataRow(ListenerBindFailure.AddressNotAvailable, false)]
    [DataRow(ListenerBindFailure.Other, false)]
    public void IsDrawnPortInUse_APortListenerBindFailure_IsTrueOnlyForAddressInUse(ListenerBindFailure failure, bool expected) =>
        Assert.AreEqual(expected, UpstreamTestCaseDrawnPortFailure.IsDrawnPortInUse(PortBindFailure(failure)));

    [TestMethod]
    [OSCondition(OperatingSystems.Windows)]
    public void IsDrawnPortInUse_AccessDeniedOnWindows_IsTrue()
    {
        Assert.IsTrue(UpstreamTestCaseDrawnPortFailure.IsDrawnPortInUse(new SocketException((int)SocketError.AccessDenied)));
        Assert.IsTrue(UpstreamTestCaseDrawnPortFailure.IsDrawnPortInUse(PortBindFailure(ListenerBindFailure.PermissionDenied)));
    }

    [TestMethod]
    [OSCondition(ConditionMode.Exclude, OperatingSystems.Windows)]
    public void IsDrawnPortInUse_AccessDeniedElsewhere_IsFalse()
    {
        Assert.IsFalse(UpstreamTestCaseDrawnPortFailure.IsDrawnPortInUse(new SocketException((int)SocketError.AccessDenied)));
        Assert.IsFalse(UpstreamTestCaseDrawnPortFailure.IsDrawnPortInUse(PortBindFailure(ListenerBindFailure.PermissionDenied)));
    }

    [TestMethod]
    public void IsDrawnPortInUse_AUnixSocketPathInUse_IsFalse()
    {
        var url = new ListenUrl("http", "localhost", 0) { UnixSocket = new UnixSocketAddress("/tmp/a.sock", isAbstract: false) };
        var exception = new ListenerBindException(url, null, ListenerBindFailure.AddressInUse, null);

        Assert.IsFalse(UpstreamTestCaseDrawnPortFailure.IsDrawnPortInUse(exception));
    }

    [TestMethod]
    public void IsDrawnPortInUse_NoListenerFailedToBind_IsFalse() =>
        Assert.IsFalse(UpstreamTestCaseDrawnPortFailure.IsDrawnPortInUse(null));

    private static ListenerBindException PortBindFailure(ListenerBindFailure failure) =>
        new(new ListenUrl("http", "127.0.0.1", 20000), null, failure, null);
}
