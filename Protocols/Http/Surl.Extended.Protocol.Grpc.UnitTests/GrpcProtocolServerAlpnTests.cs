using System.Net;
using System.Security.Authentication;
using System.Text;
using Surl.Protocol.Abstractions;

namespace Surl.Extended.Protocol.Grpc;

/// <summary>
/// <see cref="GrpcProtocolServer"/> on a <c>grpcs</c> connection whose TLS handshake agreed an ALPN protocol
/// (RFC 7301; ADR-0116 decision 13, BL-2871): <c>h2</c> is served as HTTP/2 only, <c>http/1.1</c> is told apart by
/// its first bytes (gRPC-Web over HTTP/1.1, or HTTP/2 as TLS-SRP needs), and native gRPC over HTTP/1.1 is refused.
/// </summary>
[TestClass]
public sealed class GrpcProtocolServerAlpnTests
{
    private const string Preface = "PRI * HTTP/2.0\r\n\r\nSM\r\n\r\n";
    private static readonly byte[] Hi = [0x0A, 0x02, 0x68, 0x69];
    private static readonly byte[] GoAway = [0, 0, 8, 7, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 1];

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public async Task ServeAsync_Http11AgreedAndGrpcWebRequest_IsAnsweredOverHttp11()
    {
        var connection = await ServeAsync("http/1.1", Encoding.Latin1.GetBytes(PostEcho("application/grpc-web+proto")).Concat(GrpcHttp2TestFrames.Message(Hi)).ToArray());

        var text = Encoding.Latin1.GetString(connection.WrittenBytes);
        StringAssert.StartsWith(text, "HTTP/1.1 200 OK\r\ncontent-type: application/grpc-web+proto");
        StringAssert.Contains(text, "grpc-status: 0");
    }

    [TestMethod]
    public async Task ServeAsync_Http11AgreedAndNativeGrpcRequest_IsRefusedWith415()
    {
        var connection = await ServeAsync("http/1.1", Encoding.Latin1.GetBytes(PostEcho("application/grpc")).Concat(GrpcHttp2TestFrames.Message(Hi)).ToArray());

        StringAssert.StartsWith(Encoding.Latin1.GetString(connection.WrittenBytes), "HTTP/1.1 415");
    }

    [TestMethod]
    public async Task ServeAsync_Http11AgreedAndHttp2Call_IsStillServedOverHttp2BecauseTlsSrpAgreesNothingElse()
    {
        var client = new GrpcHttp2TestFrames();
        byte[] bytes =
        [
            .. Encoding.ASCII.GetBytes(Preface),
            .. GrpcHttp2TestFrames.Start,
            .. client.Call(1, "/surl.test.Echo/Echo", endStream: false),
            .. GrpcHttp2TestFrames.Data(1, GrpcHttp2TestFrames.Message(Hi), endStream: true),
        ];

        var connection = await ServeAsync("http/1.1", bytes);

        var (fields, _, _, _) = GrpcHttp2TestFrames.Response(connection.WrittenBytes, 1);
        StringAssert.EndsWith(GrpcHttp2TestFrames.Text(fields), "grpc-status: 0");
    }

    [TestMethod]
    public async Task ServeAsync_H2AgreedAndHttp2Call_IsAnsweredOverHttp2()
    {
        var client = new GrpcHttp2TestFrames();
        byte[] bytes =
        [
            .. Encoding.ASCII.GetBytes(Preface),
            .. GrpcHttp2TestFrames.Start,
            .. client.Call(1, "/surl.test.Echo/Echo", endStream: false),
            .. GrpcHttp2TestFrames.Data(1, GrpcHttp2TestFrames.Message(Hi), endStream: true),
        ];

        var connection = await ServeAsync("h2", bytes);

        var (fields, body, ended, _) = GrpcHttp2TestFrames.Response(connection.WrittenBytes, 1);
        StringAssert.EndsWith(GrpcHttp2TestFrames.Text(fields), "grpc-status: 0");
        CollectionAssert.AreEqual(GrpcHttp2TestFrames.Message(Hi), body);
        Assert.IsTrue(ended);
    }

    [TestMethod]
    public async Task ServeAsync_H2AgreedAndHttp11Request_IsAnsweredGoAwayProtocolError()
    {
        var connection = await ServeAsync("h2", Encoding.Latin1.GetBytes(PostEcho("application/grpc-web+proto")).Concat(GrpcHttp2TestFrames.Message(Hi)).ToArray());

        CollectionAssert.AreEqual(GoAway, connection.WrittenBytes);
    }

    [TestMethod]
    public async Task ServeAsync_NoAlpnAndHttp11Request_IsStillAnsweredBySniffingTheFirstBytes()
    {
        var connection = await ServeAsync(null, Encoding.Latin1.GetBytes(PostEcho("application/grpc-web+proto")).Concat(GrpcHttp2TestFrames.Message(Hi)).ToArray());

        StringAssert.StartsWith(Encoding.Latin1.GetString(connection.WrittenBytes), "HTTP/1.1 200 OK");
    }

    private static string PostEcho(string contentType) =>
        $"POST /surl.test.Echo/Echo HTTP/1.1\r\nHost: x\r\nContent-Type: {contentType}\r\nContent-Length: 9\r\nConnection: close\r\n\r\n";

    private async Task<InMemoryConnection> ServeAsync(string? applicationProtocol, byte[] bytes)
    {
        var session = new TlsSession(SslProtocols.Tls13, default, applicationProtocol, null, null);
        var connection = new InMemoryConnection([bytes], initialTlsSession: session);
        var context = new ExchangeContext(
            1,
            new ListenUrl("grpcs", "127.0.0.1", 443).WithBoundPort(443),
            new IPEndPoint(IPAddress.Loopback, 443),
            new IPEndPoint(IPAddress.Loopback, 50000),
            new RecordingExchangeLog(),
            new ShortTimersOnlyTimeProvider(),
            TestContext.CancellationToken);

        await new GrpcProtocolServer(new AnonymousAuthenticationPolicy()).ServeAsync(connection, context);

        return connection;
    }
}
