using System.Net.Sockets;
using System.Text;

namespace Surl.Api;

// BL-2957: a retained MQTT 5 Will still waiting out its delay when the server stops is published as it stops, so a
// server started again on the same data directory holds it (ADR-0093 Amendment 2026-12-22).
public sealed partial class SurlServerTests
{
    // MQTT 5.0 3.1: CONNECT, Clean Start, Will Flag and Will Retain, Keep Alive 0, Session Expiry Interval 60,
    // client identifier "c", Will Delay Interval 30, Will Topic "w", Will Payload "gone".
    private static readonly byte[] Mqtt5ConnectWithADelayedRetainedWill =
    [
        0x10, 0x22,
        0x00, 0x04, 0x4D, 0x51, 0x54, 0x54, 0x05, 0x26, 0x00, 0x00,
        0x05, 0x11, 0x00, 0x00, 0x00, 0x3C,
        0x00, 0x01, 0x63,
        0x05, 0x18, 0x00, 0x00, 0x00, 0x1E,
        0x00, 0x01, 0x77,
        0x00, 0x04, 0x67, 0x6F, 0x6E, 0x65,
    ];

    [TestMethod]
    public async Task StopAsync_WithADelayedRetainedMqtt5WillPending_TheNextStartHoldsIt()
    {
        var directory = Directory.CreateTempSubdirectory("surl-mqtt5-will-").FullName;
        try
        {
            var options = ApiTestSeams.Options("mqtt5://127.0.0.1:0");
            options.AllowAnonymous = true;
            options.DataDirectory = directory;
            await using (var server = await SurlServer.StartAsync(options, TestContext.CancellationToken))
            {
                await LoseAConnectionAsync(server.BoundUrl, Mqtt5ConnectWithADelayedRetainedWill);
                Assert.IsNull(await server.Messages.ReadRetainedAsync("w", TestContext.CancellationToken));
            }

            await using var restarted = await SurlServer.StartAsync(options, TestContext.CancellationToken);
            var retained = await restarted.Messages.ReadRetainedAsync("w", TestContext.CancellationToken);

            Assert.AreEqual("gone", Encoding.ASCII.GetString(retained!.Payload.Span));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    // Sends the CONNECT, reads the start of the CONNACK, so the server has the connection, and closes without DISCONNECT.
    private async Task LoseAConnectionAsync(Uri url, byte[] connect)
    {
        using var client = new TcpClient();
        await client.ConnectAsync(url.Host, url.Port, TestContext.CancellationToken);
        var stream = client.GetStream();
        await stream.WriteAsync(connect, TestContext.CancellationToken);
        var header = new byte[1];
        await stream.ReadExactlyAsync(header, TestContext.CancellationToken);
        Assert.AreEqual(0x20, header[0]);
    }
}
