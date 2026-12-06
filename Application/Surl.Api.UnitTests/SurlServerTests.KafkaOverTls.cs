using System.Buffers.Binary;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Cryptography.X509Certificates;

namespace Surl.Api;

// BL-2444: Kafka:Guide-Tls-1 - kafkas carries the Kafka protocol inside implicit TLS from the first byte.
public sealed partial class SurlServerTests
{
    [TestMethod]
    public async Task KafkasWithSelfSigned_ATlsClientHandshakingFromTheFirstByte_GetsAnApiVersionsAnswerOverTls()
    {
        var options = ApiTestSeams.Options("kafkas://127.0.0.1:0");
        options.SelfSigned = true;
        await using var server = await SurlServer.StartAsync(options, TestContext.CancellationToken);
        using var pinned = X509Certificate2.CreateFromPem(server.SelfSignedCertificatePem!);

        using var client = new TcpClient();
        await client.ConnectAsync(server.BoundUrl.Host, server.BoundUrl.Port, TestContext.CancellationToken);
        await using var tls = new SslStream(client.GetStream(), false, (_, certificate, _, _) => TrustsOnly(pinned, certificate as X509Certificate2));
        await tls.AuthenticateAsClientAsync(
            new SslClientAuthenticationOptions { TargetHost = "127.0.0.1" },
            TestContext.CancellationToken);

        // Kafka guide, "Protocol": a request is an INT32 size, then the header (api_key INT16, api_version INT16,
        // correlation_id INT32, client_id NULLABLE_STRING) and the body; ApiVersions is api key 18 and
        // version 0 has an empty body.
        byte[] request = [0, 0, 0, 0x0A, 0x00, 0x12, 0x00, 0x00, 0x00, 0x00, 0x00, 0x2A, 0xFF, 0xFF];
        await tls.WriteAsync(request, TestContext.CancellationToken);
        await tls.FlushAsync(TestContext.CancellationToken);

        var size = new byte[4];
        await tls.ReadExactlyAsync(size, TestContext.CancellationToken);
        var response = new byte[BinaryPrimitives.ReadInt32BigEndian(size)];
        await tls.ReadExactlyAsync(response, TestContext.CancellationToken);

        // Response header v0 is the correlation id; ApiVersions v0 is error_code INT16, then an ARRAY of
        // (api_key INT16, min_version INT16, max_version INT16).
        Assert.AreEqual(0x2A, BinaryPrimitives.ReadInt32BigEndian(response));
        Assert.AreEqual(0, BinaryPrimitives.ReadInt16BigEndian(response.AsSpan(4)));
        var count = BinaryPrimitives.ReadInt32BigEndian(response.AsSpan(6));
        Assert.IsGreaterThan(0, count);
        Assert.HasCount(10 + (count * 6), response);
        var apiVersionsRange = Enumerable.Range(0, count)
            .Select(index => response.AsSpan(10 + (index * 6), 6).ToArray())
            .Single(entry => BinaryPrimitives.ReadInt16BigEndian(entry) == 18);
        Assert.AreEqual(0, BinaryPrimitives.ReadInt16BigEndian(apiVersionsRange.AsSpan(2)));
    }
}
