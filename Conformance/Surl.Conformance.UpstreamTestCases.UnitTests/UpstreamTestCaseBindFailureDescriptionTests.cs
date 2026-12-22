using System.Net;
using Surl.Protocol.Abstractions;

namespace Surl.Conformance.UpstreamTestCases;

/// <summary>BL-2918: a bind failure of the server halves names the scheme, transport and port that failed.</summary>
[TestClass]
public sealed class UpstreamTestCaseBindFailureDescriptionTests
{
    [TestMethod]
    public void Describe_TcpListenerOnAnEndpoint_NamesSchemeTransportAndPort()
    {
        var exception = new ListenerBindException(
            new ListenUrl("ftp", "127.0.0.1", 0), new IPEndPoint(IPAddress.Loopback, 4321), ListenerBindFailure.AddressInUse, new InvalidOperationException("taken"));

        var text = UpstreamTestCaseBindFailureDescription.Describe(exception, isDatagram: false);

        Assert.AreEqual("The ftp listener over TCP on 127.0.0.1:4321 could not bind: AddressInUse (taken).", text);
    }

    [TestMethod]
    public void Describe_DatagramListener_NamesUdp()
    {
        var exception = new ListenerBindException(
            new ListenUrl("tftp", "127.0.0.1", 0), new IPEndPoint(IPAddress.Loopback, 69), ListenerBindFailure.AddressInUse, null);

        var text = UpstreamTestCaseBindFailureDescription.Describe(exception, isDatagram: true);

        Assert.AreEqual("The tftp listener over UDP on 127.0.0.1:69 could not bind: AddressInUse.", text);
    }

    [TestMethod]
    public void Describe_UnixSocketListener_NamesThePath()
    {
        var url = new ListenUrl("http", "localhost", 0) { UnixSocket = new UnixSocketAddress("/tmp/a.sock", isAbstract: false) };
        var exception = new ListenerBindException(url, null, ListenerBindFailure.AddressInUse, null);

        var text = UpstreamTestCaseBindFailureDescription.Describe(exception, isDatagram: false);

        Assert.AreEqual("The http listener over Unix socket on /tmp/a.sock could not bind: AddressInUse.", text);
    }

    [TestMethod]
    public void Describe_NoEndpoint_FallsBackToTheListenUrlsHostAndPort()
    {
        var exception = new ListenerBindException(new ListenUrl("dns", "::1", 0), null, ListenerBindFailure.HostNotFound, null);

        var text = UpstreamTestCaseBindFailureDescription.Describe(exception, isDatagram: true);

        StringAssert.Contains(text, "::1:0");
    }
}
