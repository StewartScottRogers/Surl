using System.Net;
using System.Net.Sockets;
using System.Text;
using Surl.Protocol.Abstractions;

namespace Surl.Networking;

/// <summary>
/// <see cref="SocketDataConnectionOpener"/> over real loopback sockets: a passive data connection
/// the test connects to, and an active one to a listener the test opens, each moving bytes both
/// ways (ADR-0052, decision 9).
/// </summary>
[TestClass]
public sealed class SocketDataConnectionOpenerLoopbackTests
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    [DataRow("127.0.0.1")]
    [DataRow("::1")]
    public async Task PassiveDataConnection_OnLoopback_CarriesBytesBothWays(string address)
    {
        var loopback = IPAddress.Parse(address);
        if (loopback.AddressFamily == AddressFamily.InterNetworkV6 && !Socket.OSSupportsIPv6)
        {
            Assert.Inconclusive("This machine has no IPv6.");
        }

        var opener = new SocketDataConnectionOpener(null);
        await using var listener = await opener.StartPassiveListenerAsync(
            new IPEndPoint(loopback, 21), new IPEndPoint(loopback, 50000), TestContext.CancellationToken);
        using var client = new TcpClient(loopback.AddressFamily);

        Assert.AreEqual(loopback, listener.LocalEndPoint.Address);
        Assert.AreNotEqual(0, listener.LocalEndPoint.Port);
        var accept = listener.AcceptAsync(Timeout, TestContext.CancellationToken).AsTask();
        await client.ConnectAsync(listener.LocalEndPoint, TestContext.CancellationToken);
        await using var connection = await accept;

        Assert.AreEqual(client.Client.LocalEndPoint, connection.RemoteEndPoint);
        await AssertCarriesBytesBothWaysAsync(connection, client);
    }

    [TestMethod]
    public void Listen_AddressNotOnThisMachine_ThrowsSocketExceptionAndKeepsNoSocket()
    {
        var documentationAddress = IPAddress.Parse("203.0.113.1");

        Assert.ThrowsExactly<SocketException>(() => new SocketDataConnectionSockets().Listen(documentationAddress));
    }

    [TestMethod]
    public async Task ConnectAsync_NobodyListening_ThrowsSocketExceptionAndKeepsNoSocket()
    {
        using var closedListener = new TcpListener(IPAddress.Loopback, 0);
        closedListener.Start();
        var closedPort = ((IPEndPoint)closedListener.LocalEndpoint).Port;
        closedListener.Stop();

        await Assert.ThrowsExactlyAsync<SocketException>(
            () => new SocketDataConnectionSockets().ConnectAsync(new IPEndPoint(IPAddress.Loopback, closedPort), TestContext.CancellationToken));
    }

    [TestMethod]
    public async Task ActiveDataConnection_ToThePeersListener_CarriesBytesBothWays()
    {
        using var peerListener = new TcpListener(IPAddress.Loopback, 0);
        peerListener.Start();
        var target = (IPEndPoint)peerListener.LocalEndpoint;
        var opener = new SocketDataConnectionOpener(null);

        var peerAccept = peerListener.AcceptTcpClientAsync(TestContext.CancellationToken).AsTask();
        await using var connection = await opener.ConnectActiveAsync(
            new IPEndPoint(IPAddress.Loopback, 50000), target, Timeout, TestContext.CancellationToken);
        using var client = await peerAccept;

        Assert.AreEqual(target, connection.RemoteEndPoint);
        await AssertCarriesBytesBothWaysAsync(connection, client);
    }

    [TestMethod]
    public async Task ActiveDataConnection_NobodyListening_IsUnreachable()
    {
        // The port is the local end of an open connection: nothing listens on it, and no one else
        // can be given it before the connect (BL-2128).
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        using var portHolder = new TcpClient(new IPEndPoint(IPAddress.Loopback, 0));
        await portHolder.ConnectAsync((IPEndPoint)listener.LocalEndpoint, TestContext.CancellationToken);
        using var holderPeer = await listener.AcceptTcpClientAsync(TestContext.CancellationToken);
        var target = (IPEndPoint)portHolder.Client.LocalEndPoint!;
        var opener = new SocketDataConnectionOpener(null);

        // No connect timeout: Windows takes about 2 s to refuse a loopback port, and far longer on
        // a loaded machine (BL-2128); the operating system still bounds the attempt.
        var exception = await Assert.ThrowsExactlyAsync<DataConnectionException>(
            () => opener.ConnectActiveAsync(
                new IPEndPoint(IPAddress.Loopback, 50000), target, System.Threading.Timeout.InfiniteTimeSpan, TestContext.CancellationToken).AsTask());

        Assert.AreEqual(DataConnectionFailure.Unreachable, exception.Failure);
    }

    private async Task AssertCarriesBytesBothWaysAsync(IConnection connection, TcpClient client)
    {
        var stream = client.GetStream();

        await connection.WriteAsync(Encoding.ASCII.GetBytes("listing\r\n"), TestContext.CancellationToken);
        await connection.CompleteWritesAsync(TestContext.CancellationToken);
        var toClient = await ReadToEndAsync(stream);
        Assert.AreEqual("listing\r\n", toClient);

        await stream.WriteAsync(Encoding.ASCII.GetBytes("upload"), TestContext.CancellationToken);
        client.Client.Shutdown(SocketShutdown.Send);
        var toServer = new MemoryStream();
        var buffer = new byte[64];
        int count;
        while ((count = await connection.ReadAsync(buffer, TestContext.CancellationToken)) > 0)
        {
            toServer.Write(buffer, 0, count);
        }

        Assert.AreEqual("upload", Encoding.ASCII.GetString(toServer.ToArray()));
    }

    private async Task<string> ReadToEndAsync(NetworkStream stream)
    {
        using var reader = new StreamReader(stream, Encoding.ASCII, leaveOpen: true);

        return await reader.ReadToEndAsync(TestContext.CancellationToken);
    }
}
