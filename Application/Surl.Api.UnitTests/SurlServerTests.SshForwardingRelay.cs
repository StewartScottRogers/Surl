using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using Surl.Protocol.Abstractions;
using Surl.Protocol.Ssh;
using static Surl.Protocol.Ssh.SshTestExchange;

namespace Surl.Api;

// BL-2802: an SSH client (the shared test client of Surl.Protocol.Ssh.UnitTests, linked in) opens a direct-tcpip channel
// through a composed bastion to a real loopback echo listener, and the SshForwardedChannel events are findable.
public sealed partial class SurlServerTests
{
    private const uint ForwardingClientChannel = 3;

    [TestMethod]
    public async Task AllowTcpForwarding_ASshClientOpensADirectTcpIpChannel_RelaysBytesBothWaysAndPublishesTheEvents()
    {
        using var echo = new TcpListener(IPAddress.Loopback, 0);
        echo.Start();
        var echoPort = ((IPEndPoint)echo.LocalEndpoint).Port;
        var echoing = EchoOnceAsync(echo, TestContext.CancellationToken);
        var seams = new ApiTestSeams();
        seams.StartFiles["host.key"] = Encoding.ASCII.GetBytes(SshTestKeys.Rsa2048.ExportPkcs8PrivateKeyPem());
        var options = ApiTestSeams.Options("sftp://127.0.0.1:0");
        options.AllowAnonymous = true;
        options.AllowTcpForwarding = true;
        options.RecordExchanges = true;
        options.HostKeyFiles.Add("host.key");
        await using var server = await SurlServer.StartAsync(options, seams.Host, TestContext.CancellationToken);
        var client = new SshTestTransportClient("aes128-ctr", "hmac-sha2-256", TestContext.CancellationToken);
        seams.ListenerFactory.Accept("sftp", client.Connection);
        await client.RunFirstKeyExchangeAsync();
        client.Send(Concat([5], String("ssh-userauth")));
        CollectionAssert.AreEqual(Concat([6], String("ssh-userauth")), await client.ReceiveAsync());
        client.Send(Concat([50], String("alice"), String("ssh-connection"), String("none")));
        CollectionAssert.AreEqual(new byte[] { 52 }, await client.ReceiveAsync());

        client.Send(Concat([90], String("direct-tcpip"), UInt32(ForwardingClientChannel), UInt32(2097152), UInt32(32768), String("127.0.0.1"), UInt32((uint)echoPort), String("192.0.2.9"), UInt32(5555)));
        var confirmation = await client.ReceiveAsync();
        client.Send(Concat([94], UInt32(0), UInt32(5), Ascii("hello")));
        var echoed = await ReceiveChannelDataAsync(client);
        client.Send(Concat([97], UInt32(0)));
        var closed = await WaitForForwardedPhaseAsync(server, SshForwardedChannelPhase.Closed);
        client.Connection.CloseClientWrites();

        Assert.AreEqual((byte)91, confirmation[0]);
        CollectionAssert.AreEqual(Ascii("hello"), echoed);
        CollectionAssert.AreEqual(Ascii("hello"), await echoing);
        var opened = server.FindEvents(new SurlEventQuery { Kind = SurlEventKind.SshForwardedChannel }).OfType<SshForwardedChannelEvent>().First();
        Assert.AreEqual(SshForwardedChannelPhase.Opened, opened.Phase);
        Assert.AreEqual($"127.0.0.1:{echoPort}", opened.Target);
        Assert.AreEqual(5, closed.BytesToOrigin);
        Assert.AreEqual(5, closed.BytesFromOrigin);
    }

    private static async Task<byte[]> EchoOnceAsync(TcpListener listener, CancellationToken cancellationToken)
    {
        using var peer = await listener.AcceptTcpClientAsync(cancellationToken);
        var stream = peer.GetStream();
        var buffer = new byte[5];
        await stream.ReadExactlyAsync(buffer, cancellationToken);
        await stream.WriteAsync(buffer, cancellationToken);

        return buffer;
    }

    private static async Task<byte[]> ReceiveChannelDataAsync(SshTestTransportClient client)
    {
        while (true)
        {
            var message = await client.ReceiveAsync();
            if (message[0] == 94)
            {
                return message[9..];
            }
        }
    }

    private async Task<SshForwardedChannelEvent> WaitForForwardedPhaseAsync(SurlServer server, SshForwardedChannelPhase phase)
    {
        var query = new SurlEventQuery { Kind = SurlEventKind.SshForwardedChannel };
        while (true)
        {
            var found = await server.WaitForEventAsync(query, TimeSpan.FromSeconds(30), TestContext.CancellationToken);
            if (found is SshForwardedChannelEvent { } channel && channel.Phase == phase)
            {
                return channel;
            }

            query = new SurlEventQuery { Kind = SurlEventKind.SshForwardedChannel, AfterSequence = found.Sequence };
        }
    }
}
