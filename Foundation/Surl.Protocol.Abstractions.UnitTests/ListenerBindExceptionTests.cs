using System.Net;
using System.Net.Sockets;

namespace Surl.Protocol.Abstractions;

[TestClass]
public sealed class ListenerBindExceptionTests
{
    [TestMethod]
    public void Constructor_AddressInUse_KeepsEveryMember()
    {
        var listenUrl = new ListenUrl("http", "127.0.0.1", 8080);
        var endPoint = new IPEndPoint(IPAddress.Loopback, 8080);
        var inner = new SocketException((int)SocketError.AddressAlreadyInUse);

        var exception = new ListenerBindException(listenUrl, endPoint, ListenerBindFailure.AddressInUse, inner);

        Assert.AreSame(listenUrl, exception.ListenUrl);
        Assert.AreSame(endPoint, exception.EndPoint);
        Assert.AreEqual(ListenerBindFailure.AddressInUse, exception.Failure);
        Assert.AreSame(inner, exception.InnerException);
        Assert.AreEqual("Could not listen on http://127.0.0.1:8080: AddressInUse.", exception.Message);
    }

    [TestMethod]
    public void Constructor_HostNotFound_HasNoEndPoint()
    {
        var listenUrl = new ListenUrl("http", "no-such-host.invalid", 80);

        var exception = new ListenerBindException(listenUrl, null, ListenerBindFailure.HostNotFound, null);

        Assert.IsNull(exception.EndPoint);
        Assert.IsNull(exception.InnerException);
        Assert.AreEqual(ListenerBindFailure.HostNotFound, exception.Failure);
    }

    [TestMethod]
    [DataRow(false, "Could not listen on http://localhost:80 over unix:///tmp/surl.sock: UnixSocketPathTooLong.")]
    [DataRow(true, "Could not listen on http://localhost:80 over unix://@/tmp/surl.sock: UnixSocketPathTooLong.")]
    public void Message_UnixSocket_NamesTheSocketInCurlsWords(bool isAbstract, string expected)
    {
        var listenUrl = new ListenUrl("http", "localhost", 80)
        {
            UnixSocket = new UnixSocketAddress("/tmp/surl.sock", isAbstract),
        };

        var exception = new ListenerBindException(listenUrl, null, ListenerBindFailure.UnixSocketPathTooLong, null);

        Assert.AreEqual(expected, exception.Message);
    }

    [TestMethod]
    public void Message_NamedPipe_NamesThePipeInCurlsWords()
    {
        var listenUrl = new ListenUrl("http", "localhost", 80) { NamedPipe = new NamedPipeAddress("surl-test") };

        var exception = new ListenerBindException(listenUrl, null, ListenerBindFailure.NamedPipeUnsupported, null);

        Assert.AreEqual(
            "Could not listen on http://localhost:80 over npipe:////./pipe/surl-test: NamedPipeUnsupported.",
            exception.Message);
    }

    [TestMethod]
    public void Message_VmSocket_NamesTheEndpointInTheStatusLinesWords()
    {
        var listenUrl = new ListenUrl("http", "localhost", 80)
        {
            VmSocket = VmSocketAddress.ForVsock(VmSocketAddress.LocalCid, 5000),
        };

        var exception = new ListenerBindException(listenUrl, null, ListenerBindFailure.VmSocketUnsupported, null);

        Assert.AreEqual(
            "Could not listen on http://localhost:80 over vsock://local:5000: VmSocketUnsupported.",
            exception.Message);
    }

    [TestMethod]
    public void Constructor_NullListenUrl_Throws()
    {
        Assert.ThrowsExactly<ArgumentNullException>(
            () => new ListenerBindException(null!, null, ListenerBindFailure.Other, null));
    }
}
