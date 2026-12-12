using System.Net;
using System.Net.Http.Headers;

namespace Surl.Api;

/// <summary>
/// BL-2898: the Surly recipe grpc-web-call-a-grpc-web-service-in-csharp makes its gRPC-Web call to a server started through
/// <see cref="SurlServer"/> with only <see cref="SurlServerOptions"/>, so the recipe needs no <c>HttpListener</c>. The recipe's
/// call is an HTTP/1.1 POST, content type and accept <c>application/grpc-web+proto</c> (not <c>-text</c>), <c>X-Grpc-Web: 1</c>,
/// a body of one message frame. Frames are written from the gRPC-Web protocol document (PROTOCOL-WEB): a message frame is flag
/// 0x00 and a 4-byte big-endian length, the trailers frame is flag 0x80. The recipe's own service <c>greet.v1.Greeter/SayHello</c>
/// cannot be configured; the built-in <c>surl.test.Echo/Echo</c> answers with the request message, so the name <c>Ada</c> comes
/// back as <c>0A 03 Ada</c>. The listener is a real loopback socket on port 0.
/// </summary>
[TestClass]
public sealed class SurlyRecipeGrpcWebCallTests
{
    private const string GrpcWebProto = "application/grpc-web+proto";

    // EchoRequest { message = "Ada" }: field 1, length 3, then Ada; framed with flag 0 and length 5.
    private static readonly byte[] AdaFrame = [0x00, 0x00, 0x00, 0x00, 0x05, 0x0A, 0x03, (byte)'A', (byte)'d', (byte)'a'];

    // "grpc-status: 0\r\n" is 16 bytes.
    private static readonly byte[] OkTrailersFrame = [0x80, 0x00, 0x00, 0x00, 0x10, .. "grpc-status: 0\r\n"u8];

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public async Task Http11GrpcWebProtoPost_ToTheEchoMethod_AnswersTheMessageFrameThenAGrpcStatusZeroTrailersFrame()
    {
        await using var server = await StartAsync();
        using var client = new HttpClient();

        using var response = await client.SendAsync(Post(server, "/surl.test.Echo/Echo", AdaFrame), TestContext.CancellationToken);
        var body = await response.Content.ReadAsByteArrayAsync(TestContext.CancellationToken);

        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode);
        Assert.AreEqual(HttpVersion.Version11, response.Version);
        Assert.AreEqual(GrpcWebProto, response.Content.Headers.ContentType?.MediaType);
        CollectionAssert.AreEqual((byte[])[.. AdaFrame, .. OkTrailersFrame], body);
    }

    [TestMethod]
    public async Task Http11GrpcWebProtoPost_ToAMethodTheServerDoesNotHave_IsTrailersOnlyWithGrpcStatus12InTheHeaders()
    {
        await using var server = await StartAsync();
        using var client = new HttpClient();

        using var response = await client.SendAsync(Post(server, "/greet.v1.Greeter/Wave", AdaFrame), TestContext.CancellationToken);
        var body = await response.Content.ReadAsByteArrayAsync(TestContext.CancellationToken);

        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode);
        Assert.AreEqual("12", response.Headers.GetValues("grpc-status").Single());
        Assert.IsEmpty(body);
    }

    private async Task<SurlServer> StartAsync()
    {
        var options = new SurlServerOptions { AreExtensionsTurnedOn = true, AllowAnonymous = true };
        options.ListenUrls.Add("grpc://127.0.0.1:0");
        return await SurlServer.StartAsync(options, TestContext.CancellationToken);
    }

    private static HttpRequestMessage Post(SurlServer server, string path, byte[] frame)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, new Uri($"http://127.0.0.1:{server.BoundUrl.Port}{path}"))
        {
            Version = HttpVersion.Version11,
            VersionPolicy = HttpVersionPolicy.RequestVersionExact,
            Content = new ByteArrayContent(frame),
        };
        request.Content.Headers.ContentType = new MediaTypeHeaderValue(GrpcWebProto);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue(GrpcWebProto));
        request.Headers.Add("X-Grpc-Web", "1");
        return request;
    }
}
