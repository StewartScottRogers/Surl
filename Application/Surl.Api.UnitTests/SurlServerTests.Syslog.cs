using System.Net.Http.Headers;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.Json;

namespace Surl.Api;

// BL-3026, ADR-0232: the syslog collector started through Surl.Api over real loopback sockets on port 0. The message is
// the shared syslog specification's case S2 (59 bytes, topic syslog/local0/error), framed by its length over TCP and TLS.
public sealed partial class SurlServerTests
{
    private const string S2 = "<131>1 2026-12-25T10:00:00Z web1 backup 42 DISK - disk full";
    private const string S2Topic = "syslog/local0/error";

    // MQTT 5.0 3.1: CONNECT, Clean Start, Keep Alive 0, no properties, client identifier "s".
    private static readonly byte[] Mqtt5SubscriberConnect =
        [0x10, 0x0E, 0x00, 0x04, 0x4D, 0x51, 0x54, 0x54, 0x05, 0x02, 0x00, 0x00, 0x00, 0x00, 0x01, 0x73];

    // MQTT 5.0 3.8: SUBSCRIBE, packet identifier 1, no properties, "syslog/local0/error" at QoS 0.
    private static readonly byte[] Mqtt5SubscribeToS2Topic = [0x82, 0x19, 0x00, 0x01, 0x00, 0x00, 0x13, .. "syslog/local0/error"u8, 0x00];

    [TestMethod]
    [Timeout(60000)]
    public async Task StartAsync_SyslogAndSyslogs_S2SentOverUdpTcpAndTlsReachesAnMqtt5SubscriberAndTheTopicLog()
    {
        var token = TestContext.CancellationToken;
        var directory = Directory.CreateTempSubdirectory("surl-syslog-").FullName;
        try
        {
            var tokenFile = Path.Combine(directory, "token.txt");
            await File.WriteAllTextAsync(tokenFile, ControlToken + "\n", token);
            var options = ApiTestSeams.Options("syslog://127.0.0.1:0", "syslogs://127.0.0.1:0", "mqtt5://127.0.0.1:0");
            options.AllowAnonymous = true;
            options.SelfSigned = true;
            options.ControlListenUrl = "http://127.0.0.1:0";
            options.ControlTokenFile = tokenFile;
            await using var server = await SurlServer.StartAsync(options, token);
            var syslogPort = server.BoundUrls.Where(url => url.Scheme == "syslog").Select(url => url.Port).Distinct().Single();
            var syslogsUrl = server.BoundUrls.Single(url => url.Scheme == "syslogs");

            using var subscriber = new TcpClient();
            var mqtt = server.BoundUrls.Single(url => url.Scheme == "mqtt5");
            await subscriber.ConnectAsync(mqtt.Host, mqtt.Port, token);
            var subscription = subscriber.GetStream();
            await subscription.WriteAsync(Mqtt5SubscriberConnect, token);
            Assert.AreEqual(0x20, (await ReadMqttPacketAsync(subscription)).Header);
            await subscription.WriteAsync(Mqtt5SubscribeToS2Topic, token);
            Assert.AreEqual(0x90, (await ReadMqttPacketAsync(subscription)).Header);

            using (var udp = new UdpClient())
            {
                await udp.SendAsync(Encoding.ASCII.GetBytes(S2), "127.0.0.1", syslogPort, token);
                await AssertDeliveredS2Async(subscription);
            }

            using var tcp = new TcpClient();
            await tcp.ConnectAsync("127.0.0.1", syslogPort, token);
            await tcp.GetStream().WriteAsync(Encoding.ASCII.GetBytes("59 " + S2), token);
            await AssertDeliveredS2Async(subscription);

            using var pinned = X509Certificate2.CreateFromPem(server.SelfSignedCertificatePem!);
            using var secured = new TcpClient();
            await secured.ConnectAsync(syslogsUrl.Host, syslogsUrl.Port, token);
            await using var tls = new SslStream(secured.GetStream(), false, (_, certificate, _, _) => TrustsOnly(pinned, certificate as X509Certificate2));
            await tls.AuthenticateAsClientAsync(new SslClientAuthenticationOptions { TargetHost = "127.0.0.1" }, token);
            await tls.WriteAsync(Encoding.ASCII.GetBytes("59 " + S2), token);
            await tls.FlushAsync(token);
            await AssertDeliveredS2Async(subscription);

            using var client = new HttpClient();
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", ControlToken);
            var answer = await client.GetStringAsync(new Uri(server.ControlUrl!, "v1/topics/syslog%2Flocal0%2Ferror/log"), token);
            using var log = JsonDocument.Parse(answer);
            CollectionAssert.AreEqual(
                new[] { S2, S2, S2 },
                log.RootElement.GetProperty("records").EnumerateArray().Select(record => record.GetProperty("text").GetString()).ToArray());
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    // MQTT 5.0 3.3: a QoS 0 PUBLISH is the topic, then the properties behind their length, then the payload.
    // RFC 5425 section 4.4: a receiver sent a close_notify answers with its own. TLS 1.2 keeps each record's type in
    // clear, so the answer is seen on the wire as an alert record (type 21) before the connection ends.
    [TestMethod]
    [Timeout(60000)]
    public async Task StartAsync_SyslogsSenderSendsCloseNotify_IsAnsweredWithCloseNotify()
    {
        var token = TestContext.CancellationToken;
        var options = ApiTestSeams.Options("syslogs://127.0.0.1:0");
        options.AllowAnonymous = true;
        options.SelfSigned = true;
        options.AreExtensionsTurnedOn = true;
        await using var server = await SurlServer.StartAsync(options, token);
        using var sender = new TcpClient();
        await sender.ConnectAsync("127.0.0.1", server.BoundUrls[0].Port, token);
        await using var tls = new SslStream(sender.GetStream(), leaveInnerStreamOpen: true, (_, _, _, _) => true);
        await tls.AuthenticateAsClientAsync(
            new SslClientAuthenticationOptions { TargetHost = "127.0.0.1", EnabledSslProtocols = SslProtocols.Tls12 }, token);
        await tls.WriteAsync(Encoding.ASCII.GetBytes("59 " + S2), token);

        await tls.ShutdownAsync();
        using var answer = new MemoryStream();
        await sender.GetStream().CopyToAsync(answer, token);

        var bytes = answer.ToArray();
        Assert.IsNotEmpty(bytes);
        Assert.AreEqual(21, bytes[0]);
        Assert.AreEqual(bytes.Length, 5 + ((bytes[3] << 8) | bytes[4]), "The alert is the only record sent.");
    }

    private async Task AssertDeliveredS2Async(NetworkStream subscription)
    {
        var (header, body) = await ReadMqttPacketAsync(subscription);
        Assert.AreEqual(0x30, header);
        var topicLength = (body[0] << 8) | body[1];
        Assert.AreEqual(S2Topic, Encoding.UTF8.GetString(body, 2, topicLength));
        Assert.AreEqual(0, body[2 + topicLength], "no properties");
        Assert.AreEqual(S2, Encoding.ASCII.GetString(body.AsSpan(3 + topicLength)));
    }

    // Every packet read here has a remaining length under 128, so it is one byte.
    private async Task<(byte Header, byte[] Body)> ReadMqttPacketAsync(NetworkStream stream)
    {
        var fixedHeader = new byte[2];
        await stream.ReadExactlyAsync(fixedHeader, TestContext.CancellationToken);
        Assert.IsLessThan(0x80, fixedHeader[1]);
        var body = new byte[fixedHeader[1]];
        await stream.ReadExactlyAsync(body, TestContext.CancellationToken);
        return (fixedHeader[0], body);
    }
}
