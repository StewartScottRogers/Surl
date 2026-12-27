namespace Surl.Conformance.CurlPort;

/// <summary>
/// The pinned Curl port's <c>--grpc-web</c> client against a live <c>surl grpc://</c> (BL-2762, ADR-0083 decisions 1
/// to 3), over HTTP/2 with prior knowledge and over HTTP/1.1. The only assertions are on surl's side: the note
/// <c>gRPC-Web call /surl.test.Echo/Echo (binary, HTTP/x)</c> that surl's <c>-v</c> log writes when the server
/// recognised the call as gRPC-Web, which names the method reached, the encoding and the HTTP version, and that the
/// client's exit code is 0. What the client prints is never an expected value. Inconclusive when no pinned client is
/// installed or when the pinned client does not accept <c>--grpc-web</c> (it is absent from its <c>--help all</c>,
/// so the option is probed by running it). The client is given an <c>http://</c> URL because on <c>grpc://</c> it
/// speaks plain gRPC over HTTP/2 whatever <c>--grpc-web</c> and <c>--http1.1</c> say (measured at the pinned commit).
/// </summary>
[TestClass]
[TestCategory("Integration")]
public sealed class CurlPortClientCallsGrpcWebMethodsOnSurlTests
{
    // The protobuf message EchoRequest { message = "hello" }: field 1, length 5. The port frames it as a gRPC-Web
    // message itself and, on http://, sends the -d bytes as they are (no .proto JSON conversion), so the file holds protobuf.
    private static readonly byte[] EchoRequestMessage = [0x0A, 0x05, .. "hello"u8];

    private IsolatedCurlHome localFiles = null!;

    public TestContext TestContext { get; set; } = null!;

    [TestInitialize]
    public void CreateLocalFiles() => localFiles = new IsolatedCurlHome();

    [TestCleanup]
    public void DeleteLocalFiles() => localFiles.Dispose();

    [TestMethod]
    [Description("Grpc:Web-1, Grpc:Surl-Echo-1: a --grpc-web call over HTTP/2 with prior knowledge reaches Echo and surl serves it as gRPC-Web over HTTP/2")]
    public async Task GrpcWebCall_OverHttp2PriorKnowledge_ReachesEchoAsGrpcWebOverHttp2()
    {
        await AssertServedAsGrpcWebAsync("--http2-prior-knowledge", "HTTP/2");
    }

    [TestMethod]
    [Description("Grpc:Web-1, Grpc:Surl-Echo-1: a --grpc-web call over HTTP/1.1 reaches Echo and surl serves it as gRPC-Web over HTTP/1.1")]
    public async Task GrpcWebCall_OverHttp11_ReachesEchoAsGrpcWebOverHttp11()
    {
        await AssertServedAsGrpcWebAsync("--http1.1", "HTTP/1.1");
    }

    private async Task AssertServedAsGrpcWebAsync(string httpVersionOption, string expectedVersionName)
    {
        var probe = await PinnedCurlPortClientOnThisMachine.RunAsync(TestContext, "-sS", "-m", "5", "--grpc-web", "http://127.0.0.1:1/");
        if (probe.StandardError.Contains("is unknown", StringComparison.Ordinal))
        {
            Assert.Inconclusive("The pinned Curl port client does not accept --grpc-web, so it cannot make a gRPC-Web call.");
        }

        await using var surl = await SurlOnLoopback.StartInMemoryAsync("grpc", ["--allow-anonymous", "-v"], TestContext.CancellationToken);
        var message = await localFiles.WriteFileAsync("echo-request.bin", EchoRequestMessage, TestContext.CancellationToken);

        var result = await PinnedCurlPortClientOnThisMachine.RunAsync(
            TestContext, "-sS", "-m", "20", httpVersionOption, "--grpc-web", "--data-binary", $"@{message}",
            $"http://127.0.0.1:{surl.BaseUrl.Port}/surl.test.Echo/Echo");

        var diagnostics = $"{result}; stderr: {result.StandardError}; surl: {surl.Log}";
        Assert.AreEqual(0, result.ExitCode, diagnostics);
        await surl.WaitForLogAsync($"gRPC-Web call /surl.test.Echo/Echo (binary, {expectedVersionName})", TestContext.CancellationToken);
    }
}
