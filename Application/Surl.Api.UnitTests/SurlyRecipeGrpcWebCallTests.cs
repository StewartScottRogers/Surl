using System.Net;
using System.Net.Http.Headers;
using Surl.Protocol.Abstractions;

namespace Surl.Api;

/// <summary>
/// BL-2898: the Surly recipe grpc-web-call-a-grpc-web-service-in-csharp makes its gRPC-Web call to a server started through
/// <see cref="SurlServer"/> with only <see cref="SurlServerOptions"/>, so the recipe needs no <c>HttpListener</c>. The recipe's
/// call is an HTTP/1.1 POST, content type and accept <c>application/grpc-web+proto</c> (not <c>-text</c>), <c>X-Grpc-Web: 1</c>,
/// a body of one message frame. Frames are written from the gRPC-Web protocol document (PROTOCOL-WEB): a message frame is flag
/// 0x00 and a 4-byte big-endian length, the trailers frame is flag 0x80. The recipe's own service <c>greet.v1.Greeter/SayHello</c>
/// is scripted by seeds (ADR-0116 amendment 3, BL-2902); the built-in <c>surl.test.Echo/Echo</c> answers with the request message, so the name <c>Ada</c> comes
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

    // HelloReply { message = "Hello, Ada." }: field 1, length 11, so the message is 13 bytes, framed with flag 0 and length 13.
    private static readonly byte[] HelloAdaFrame = [0x00, 0x00, 0x00, 0x00, 0x0D, 0x0A, 0x0B, .. "Hello, Ada."u8];

    // HelloRequest { name = "" } is the empty message: flag 0 and length 0.
    private static readonly byte[] EmptyNameFrame = [0x00, 0x00, 0x00, 0x00, 0x00];

    // base64 of 0A 0B "Hello, Ada." with its padding = percent-encoded, as a --seed field needs.
    private const string SayHelloAnswersHelloAda = "grpc:add_method;service=greet.v1.Greeter;method=SayHello;message_base64=CgtIZWxsbywgQWRhLg%3D%3D";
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

    [TestMethod]
    public async Task Http11GrpcWebProtoPost_ToTheScriptedSayHello_AnswersTheConfiguredMessageFrameThenAGrpcStatusZeroTrailersFrame()
    {
        await using var server = await StartAsync(SayHelloAnswersHelloAda);
        using var client = new HttpClient();

        using var response = await client.SendAsync(Post(server, "/greet.v1.Greeter/SayHello", AdaFrame), TestContext.CancellationToken);
        var body = await response.Content.ReadAsByteArrayAsync(TestContext.CancellationToken);

        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode);
        Assert.AreEqual(HttpVersion.Version11, response.Version);
        Assert.AreEqual(GrpcWebProto, response.Content.Headers.ContentType?.MediaType);
        CollectionAssert.AreEqual((byte[])[.. HelloAdaFrame, .. OkTrailersFrame], body);
    }

    [TestMethod]
    public async Task Http11GrpcWebProtoPost_ToTheScriptedSayHelloWithAFailure_IsTrailersOnlyWithTheChosenGrpcStatusAndMessage()
    {
        await using var server = await StartAsync(SayHelloAnswersHelloAda, "grpc:add_method;service=greet.v1.Greeter;method=SayHello;status_code=3;status_message=name is required");
        using var client = new HttpClient();

        using var response = await client.SendAsync(Post(server, "/greet.v1.Greeter/SayHello", EmptyNameFrame), TestContext.CancellationToken);
        var body = await response.Content.ReadAsByteArrayAsync(TestContext.CancellationToken);

        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode);
        Assert.AreEqual("3", response.Headers.GetValues("grpc-status").Single());
        Assert.AreEqual("name is required", Uri.UnescapeDataString(response.Headers.GetValues("grpc-message").Single()));
        Assert.IsEmpty(body);
    }

    [TestMethod]
    public async Task Http11GrpcWebProtoPost_ToAMethodScriptedAfterStart_IsAnsweredAndAResetForgetsIt()
    {
        await using var server = await StartAsync();
        using var client = new HttpClient();
        await server.RunStoreOperationAsync(
            new StoreName("grpc"),
            "add_method",
            new Dictionary<string, StoreArgumentValue>
            {
                ["service"] = StoreArgumentValue.Text("greet.v1.Greeter"),
                ["method"] = StoreArgumentValue.Text("SayHello"),
                ["message_base64"] = StoreArgumentValue.Text("CgtIZWxsbywgQWRhLg=="),
            },
            TestContext.CancellationToken);

        using var answered = await client.SendAsync(Post(server, "/greet.v1.Greeter/SayHello", AdaFrame), TestContext.CancellationToken);
        await server.ResetAsync(TestContext.CancellationToken);
        using var forgotten = await client.SendAsync(Post(server, "/greet.v1.Greeter/SayHello", AdaFrame), TestContext.CancellationToken);

        CollectionAssert.AreEqual((byte[])[.. HelloAdaFrame, .. OkTrailersFrame], await answered.Content.ReadAsByteArrayAsync(TestContext.CancellationToken));
        Assert.AreEqual("12", forgotten.Headers.GetValues("grpc-status").Single());
    }
    private async Task<SurlServer> StartAsync(params string[] seeds)
    {
        var options = new SurlServerOptions { AreExtensionsTurnedOn = true, AllowAnonymous = true };
        options.ListenUrls.Add("grpc://127.0.0.1:0");
        foreach (var seed in seeds)
        {
            options.Seeds.Add(seed);
        }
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
