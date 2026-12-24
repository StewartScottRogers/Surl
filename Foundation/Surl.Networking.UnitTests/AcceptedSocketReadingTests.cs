using System.Net;
using System.Net.Sockets;
using Surl.Protocol.Abstractions;

namespace Surl.Networking;

/// <summary>
/// The socket-call arms a vanished client reaches (BL-2947), driven on every platform by a socket call that throws.
/// </summary>
[TestClass]
public sealed class AcceptedSocketReadingTests
{
    private static Socket NewSocket() => new(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);

    [TestMethod]
    public void ReadOrReleaseLost_WhenTheReadSucceeds_ReturnsItAndKeepsTheSocket()
    {
        using var socket = NewSocket();

        var result = AcceptedSocketReading.ReadOrReleaseLost(socket, _ => 7);

        Assert.AreEqual(7, result);
        Assert.AreEqual(0, socket.Available);
    }

    [TestMethod]
    public void ReadOrReleaseLost_WhenTheClientHasReset_ReleasesTheSocketAndThrowsAcceptedSocketLost()
    {
        using var socket = NewSocket();

        var lost = Assert.ThrowsExactly<AcceptedSocketLostException>(() =>
            AcceptedSocketReading.ReadOrReleaseLost<int>(socket, _ => throw new SocketException((int)SocketError.ConnectionReset)));

        Assert.IsInstanceOfType<SocketException>(lost.InnerException);
        Assert.ThrowsExactly<ObjectDisposedException>(() => _ = socket.Available);
    }

    [TestMethod]
    public void RemoteEndPointOrNull_WhenTheReadSucceeds_ReturnsTheEndPoint()
    {
        using var socket = NewSocket();
        var endPoint = new IPEndPoint(IPAddress.Loopback, 5);

        Assert.AreSame(endPoint, AcceptedSocketReading.RemoteEndPointOrNull(socket, _ => endPoint));
    }

    [TestMethod]
    public void RemoteEndPointOrNull_WhenThePeerVanished_ReturnsNull()
    {
        using var socket = NewSocket();

        var result = AcceptedSocketReading.RemoteEndPointOrNull(socket, _ => throw new SocketException((int)SocketError.NotConnected));

        Assert.IsNull(result);
    }

    [TestMethod]
    public void IgnoreGoneConnection_WhenTheCallIsRefused_ReturnsNormally()
    {
        var ran = false;

        AcceptedSocketReading.IgnoreGoneConnection(() =>
        {
            ran = true;
            throw new SocketException((int)SocketError.InvalidArgument);
        });

        Assert.IsTrue(ran);
    }

    [TestMethod]
    public void IgnoreGoneConnection_WhenAnotherExceptionIsThrown_LetsItThrough()
    {
        Assert.ThrowsExactly<InvalidOperationException>(() =>
            AcceptedSocketReading.IgnoreGoneConnection(() => throw new InvalidOperationException()));
    }

    [TestMethod]
    public void VsockCreate_OnAnyPlatform_MakesASocketOrIsRefusedWithASocketException()
    {
        try
        {
            using var socket = VsockSocketFactory.Create();

            Assert.IsNotNull(socket);
        }
        catch (SocketException)
        {
            // Off Linux, or on a kernel without vsock, the system refuses; that is the other answer.
        }
    }

    [TestMethod]
    public void AcceptOrDropClient_WhenTheRuntimeCannotCopyThePeerAddress_DropsTheClient()
    {
        var reports = new List<string>();

        var result = UnixSocketConnectionListener.AcceptOrDropClient(
            () => throw new ArgumentException("Destination is too short"), reports.Add, CancellationToken.None);

        Assert.IsNull(result);
        CollectionAssert.AreEqual(new[] { "the runtime could not accept it: Destination is too short" }, reports);
    }

    [TestMethod]
    public void AcceptOrDropClient_WhenAClientIsAccepted_ReturnsIt()
    {
        using var socket = NewSocket();

        Assert.AreSame(socket, UnixSocketConnectionListener.AcceptOrDropClient(() => socket, static _ => { }, CancellationToken.None));
    }

    [TestMethod]
    public void MakeOwnerOnly_OffWindowsForAFile_SetsOwnerReadAndWrite()
    {
        string? path = null;
        UnixFileMode? mode = null;

        UnixSocketConnectionListener.MakeOwnerOnly(new UnixSocketAddress("/tmp/surl.sock", false), false, (p, m) => { path = p; mode = m; });

        Assert.AreEqual("/tmp/surl.sock", path);
        Assert.AreEqual(UnixFileMode.UserRead | UnixFileMode.UserWrite, mode);
    }

    [TestMethod]
    public void MakeOwnerOnly_OnWindowsOrForAnAbstractName_SetsNothing()
    {
        UnixSocketConnectionListener.MakeOwnerOnly(new UnixSocketAddress("/tmp/surl.sock", false), true, (_, _) => Assert.Fail("set on Windows"));
        UnixSocketConnectionListener.MakeOwnerOnly(new UnixSocketAddress("surl", true), false, (_, _) => Assert.Fail("set on an abstract name"));
    }
}
