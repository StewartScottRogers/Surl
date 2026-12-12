using System.Net.Security;
using System.Net.Sockets;
using System.Text;
using Surl.Cli;
using Surl.Networking;
using Surl.Protocol.Abstractions;

namespace Surl.Composition;

/// <summary>
/// A <c>grpcs</c> listener composed with <c>--self-signed</c> on a real loopback socket offers ALPN <c>h2</c> then
/// <c>http/1.1</c> (ADR-0116 decision 13, BL-2871): a TLS client offering only <c>http/1.1</c> is served gRPC-Web over
/// HTTP/1.1, one offering <c>h2</c> is served HTTP/2, native gRPC over HTTP/1.1 is refused, and a client offering
/// neither gets the platform's TLS answer.
/// </summary>
public sealed partial class SurlServerCompositionTests
{
    private static readonly byte[] GrpcWebHiFrame = [0, 0, 0, 0, 4, 0x0A, 0x02, 0x68, 0x69];

    [TestMethod]
    public async Task ServeAsync_GrpcsClientOffersOnlyHttp11_AgreesOnHttp11AndGetsAGrpcWebReply()
    {
        var reply = await ExchangeWithGrpcsAsync([SslApplicationProtocol.Http11], "application/grpc-web+proto");

        Assert.AreEqual("http/1.1", reply.Protocol);
        StringAssert.StartsWith(reply.Text, "HTTP/1.1 200 OK\r\ncontent-type: application/grpc-web+proto");
        StringAssert.Contains(reply.Text, "grpc-status: 0");
    }

    [TestMethod]
    public async Task ServeAsync_GrpcsClientOffersOnlyHttp11AndCallsNativeGrpc_IsRefusedWith415()
    {
        var reply = await ExchangeWithGrpcsAsync([SslApplicationProtocol.Http11], "application/grpc");

        Assert.AreEqual("http/1.1", reply.Protocol);
        StringAssert.StartsWith(reply.Text, "HTTP/1.1 415");
    }

    [TestMethod]
    public async Task ServeAsync_GrpcsClientOffersH2_AgreesOnH2AndIsServedHttp2()
    {
        var reply = await ExchangeWithGrpcsAsync([SslApplicationProtocol.Http2, SslApplicationProtocol.Http11], null);

        Assert.AreEqual("h2", reply.Protocol);
        // The server's first frame is HTTP/2 SETTINGS (type 4), not an HTTP/1.1 status line.
        Assert.AreEqual(4, reply.Bytes[3]);
    }

    [TestMethod]
    public async Task ServeAsync_GrpcsClientOffersNeitherH2NorHttp11_IsRefusedAsTheTlsStackDoes()
    {
        await Assert.ThrowsAsync<Exception>(() => ExchangeWithGrpcsAsync([new SslApplicationProtocol("dot")], "application/grpc-web+proto"));
    }

    private async Task<(string? Protocol, byte[] Bytes, string Text)> ExchangeWithGrpcsAsync(List<SslApplicationProtocol> offered, string? postContentType)
    {
        var seams = new StartTestSeams().Seams with
        {
            AreExtensionsTurnedOn = true,
            CreateListenerFactory = settings => new SocketListenerFactory(settings),
        };
        var start = await SurlServerComposition.ComposeAsync(
            CommandLineParser.Parse(["--self-signed", "--allow-anonymous", "grpcs://127.0.0.1:0"], ["grpcs"]).CommandLine
                ?? throw new AssertFailedException("The command line was refused."),
            seams,
            TestContext.CancellationToken);
        Assert.IsNull(start.Failure);
        await using var serving = start.Serving!;
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CancellationToken);
        var bound = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
        var serve = serving.ServeAsync(
            StartTestSeams.Outputs(TextWriter.Null, urls => bound.SetResult(urls[0].BoundPort ?? urls[0].Port)),
            stop.Token);
        var port = await bound.Task.WaitAsync(TestContext.CancellationToken);

        try
        {
            using var tcp = new TcpClient();
            await tcp.ConnectAsync("127.0.0.1", port, TestContext.CancellationToken);
            await using var tls = new SslStream(tcp.GetStream(), false, (_, _, _, _) => true);
            await tls.AuthenticateAsClientAsync(
                new SslClientAuthenticationOptions { TargetHost = "localhost", ApplicationProtocols = offered },
                TestContext.CancellationToken);

            byte[] request = postContentType is null
                ? "PRI * HTTP/2.0\r\n\r\nSM\r\n\r\n\0\0\0\x04\0\0\0\0\0"u8.ToArray()
                : [.. Encoding.ASCII.GetBytes(
                        $"POST /surl.test.Echo/Echo HTTP/1.1\r\nHost: x\r\nContent-Type: {postContentType}\r\nContent-Length: {GrpcWebHiFrame.Length}\r\nConnection: close\r\n\r\n"),
                    .. GrpcWebHiFrame];
            await tls.WriteAsync(request, TestContext.CancellationToken);
            var received = new byte[16384];
            var count = await tls.ReadAsync(received, TestContext.CancellationToken);
            while (postContentType is not null && count < received.Length)
            {
                var more = await tls.ReadAsync(received.AsMemory(count), TestContext.CancellationToken);
                if (more == 0)
                {
                    break;
                }

                count += more;
            }

            var bytes = received[..count];

            return (tls.NegotiatedApplicationProtocol.ToString(), bytes, Encoding.Latin1.GetString(bytes));
        }
        finally
        {
            await stop.CancelAsync();
            await serve;
        }
    }
}
