using Surl.Protocol.Abstractions;

namespace Surl.Output;

[TestClass]
public sealed class ListenerStatusLineTests
{
    [TestMethod]
    [DataRow("http", "127.0.0.1", 8080, 8080, "Listening on http://127.0.0.1:8080/", DisplayName = "IPv4")]
    [DataRow("http", "127.0.0.1", 0, 49731, "Listening on http://127.0.0.1:49731/", DisplayName = "IPv4, port 0 shows the bound port")]
    [DataRow("http", "::1", 0, 49731, "Listening on http://[::1]:49731/", DisplayName = "IPv6 bracketed, port 0 shows the bound port")]
    [DataRow("http", "::", 8080, 8080, "Listening on http://[::]:8080/", DisplayName = "IPv6 any address bracketed")]
    [DataRow("http", "fe80::1%eth0", 8080, 8080, "Listening on http://[fe80::1%25eth0]:8080/", DisplayName = "IPv6 zone as %25")]
    [DataRow("tftp", "0.0.0.0", 69, 69, "Listening on tftp://0.0.0.0:69/", DisplayName = "ADR example: tftp")]
    [DataRow("http", "localhost", 80, 80, "Listening on http://localhost:80/", DisplayName = "ADR example: host name")]
    public void Write_BoundListenUrl_WritesTheAdrLine(string scheme, string host, int port, int boundPort, string expected)
    {
        using var writer = new StringWriter();
        var statusLine = new ListenerStatusLine(writer);

        statusLine.Write(new ListenUrl(scheme, host, port).WithBoundPort(boundPort));

        Assert.AreEqual(expected + Environment.NewLine, writer.ToString());
    }

    [TestMethod]
    public void Write_TwoListenUrls_WritesOneLineEachInOrder()
    {
        using var writer = new StringWriter();
        var statusLine = new ListenerStatusLine(writer);

        statusLine.Write(new ListenUrl("http", "127.0.0.1", 8080).WithBoundPort(8080));
        statusLine.Write(new ListenUrl("http", "::1", 0).WithBoundPort(50000));

        Assert.AreEqual(
            "Listening on http://127.0.0.1:8080/" + Environment.NewLine
            + "Listening on http://[::1]:50000/" + Environment.NewLine,
            writer.ToString());
    }

    [TestMethod]
    public void FormatBoundListenUrl_IPv6_ReturnsTheUrlWithoutPrefix() =>
        Assert.AreEqual("http://[::1]:49731/", ListenerStatusLine.FormatBoundListenUrl(new ListenUrl("http", "::1", 0).WithBoundPort(49731)));

    [TestMethod]
    public void Format_UnboundListenUrl_Throws() =>
        Assert.ThrowsExactly<ArgumentException>(() => ListenerStatusLine.Format(new ListenUrl("http", "127.0.0.1", 0)));

    [TestMethod]
    [DataRow("/tmp/surl.sock", false, "Listening on http://localhost:80/ over unix:///tmp/surl.sock", DisplayName = "Socket file")]
    [DataRow("surl-test", true, "Listening on http://localhost:80/ over unix://@surl-test", DisplayName = "Abstract name")]
    public void Format_UnixSocketListenUrl_NamesThePortAskedForAndTheSocket(string name, bool isAbstract, string expected)
    {
        var listenUrl = new ListenUrl("http", "localhost", 80) { UnixSocket = new UnixSocketAddress(name, isAbstract) };

        var line = ListenerStatusLine.Format(listenUrl);

        Assert.AreEqual(expected, line);
    }

    [TestMethod]
    public void Format_NamedPipeListenUrl_NamesThePortAskedForAndThePipeInCurlStyleWords()
    {
        var listenUrl = new ListenUrl("http", "localhost", 80) { NamedPipe = new NamedPipeAddress("surl-0123") };

        var line = ListenerStatusLine.Format(listenUrl);

        Assert.AreEqual("Listening on http://localhost:80/ over npipe:////./pipe/surl-0123", line);
    }

    [TestMethod]
    public void Format_VsockListenUrl_NamesThePortAskedForAndTheEndpointAsBound()
    {
        var listenUrl = new ListenUrl("http", "localhost", 80) { VmSocket = VmSocketAddress.ForVsock(VmSocketAddress.LocalCid, 40001) };

        Assert.AreEqual("Listening on http://localhost:80/ over vsock://local:40001", ListenerStatusLine.Format(listenUrl));
    }

    [TestMethod]
    public void Format_HyperVListenUrl_NamesTheVmAndTheService()
    {
        var service = VmSocketAddress.ServiceIdForPort(2761);
        var listenUrl = new ListenUrl("http", "localhost", 80)
        {
            VmSocket = VmSocketAddress.ForHyperV(VmSocketAddress.LoopbackVmId, service),
        };

        Assert.AreEqual($"Listening on http://localhost:80/ over hyperv://loopback/{service:D}", ListenerStatusLine.Format(listenUrl));
    }

    [TestMethod]
    public void FormatBoundListenUrl_VmSocketListenUrl_ReturnsTheUrlWithThePortAskedFor() =>
        Assert.AreEqual(
            "http://localhost:8080/",
            ListenerStatusLine.FormatBoundListenUrl(
                new ListenUrl("http", "localhost", 8080) { VmSocket = VmSocketAddress.ForVsock(VmSocketAddress.HostCid, 5) }));

    [TestMethod]
    public void FormatBoundListenUrl_NamedPipeListenUrl_ReturnsTheUrlWithThePortAskedFor() =>
        Assert.AreEqual(
            "http://localhost:8080/",
            ListenerStatusLine.FormatBoundListenUrl(new ListenUrl("http", "localhost", 8080) { NamedPipe = new NamedPipeAddress("p") }));

    [TestMethod]
    public void FormatBoundListenUrl_UnixSocketListenUrl_ReturnsTheUrlWithThePortAskedFor() =>
        Assert.AreEqual(
            "http://localhost:8080/",
            ListenerStatusLine.FormatBoundListenUrl(
                new ListenUrl("http", "localhost", 8080) { UnixSocket = new UnixSocketAddress("s.sock", isAbstract: false) }));

    [TestMethod]
    public void FormatBoundListenUrl_Null_Throws() =>
        Assert.ThrowsExactly<ArgumentNullException>(() => ListenerStatusLine.FormatBoundListenUrl(null!));

    [TestMethod]
    public void Constructor_NullWriter_Throws() =>
        Assert.ThrowsExactly<ArgumentNullException>(() => new ListenerStatusLine(null!));
}
