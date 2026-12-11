using System.Net;
using System.Text;
using Surl.Http2;
using Surl.PeerDisclosure;
using Surl.Protocol.Abstractions;
using static Surl.Extended.Protocol.Grpc.GrpcHttp2TestFrames;

namespace Surl.Extended.Protocol.Grpc;

/// <summary>
/// What a gRPC client may learn (NFR-019, ADR-0207 layer 2): behind a refused login, an unknown method, a service
/// that fails with a planted path, user name and message, and a message past the limit, no byte the client receives -
/// raw frames, decoded header fields or message body - holds a planted value.
/// </summary>
[TestClass]
public sealed class PeerDisclosureTests
{
    private const string EchoPath = "/surl.test.Echo/Echo";
    private const string FaultingPath = "/surl.test.Faulting/Fail";
    private static readonly byte[] Hi = [0x0A, 0x02, 0x68, 0x69];

    public TestContext TestContext { get; set; } = null!;

    private static GrpcService FaultingService(Exception failure) => new(
        "surl.test.Faulting",
        [new GrpcMethod("Fail", false, false, (_, _) => throw failure)]);

    [TestMethod]
    public async Task ServeStreamAsync_RefusedLogin_SendsNoPlantedValue()
    {
        var session = new UnitTestHttpAuthenticationSession(_ => new HttpAuthenticationVerdict(HttpAuthenticationOutcome.Challenge, ["Basic realm=\"surl\""], PlantedPeerSecrets.UserName));

        var seen = await CallAsync(EchoPath, session, [EchoService.Service], basicUser: PlantedPeerSecrets.UserName);

        Assert.IsFalse(PlantedPeerSecrets.ContainsAny(seen), "A refused login told the client a planted value.");
    }

    [TestMethod]
    public async Task ServeStreamAsync_ForbiddenAccount_SendsNoPlantedValue()
    {
        var session = new UnitTestHttpAuthenticationSession(_ => new HttpAuthenticationVerdict(HttpAuthenticationOutcome.Forbidden, [], PlantedPeerSecrets.UserName));

        var seen = await CallAsync(EchoPath, session, [EchoService.Service], basicUser: PlantedPeerSecrets.UserName);

        Assert.IsFalse(PlantedPeerSecrets.ContainsAny(seen), "A forbidden account's name reached the client.");
    }

    [TestMethod]
    public async Task ServeStreamAsync_UnknownMethod_SendsNoPlantedValue()
    {
        var seen = await CallAsync("/surl.test.Echo/Missing", UnitTestHttpAuthenticationSession.ProceedingEveryRequest, [EchoService.Service]);

        Assert.IsFalse(PlantedPeerSecrets.ContainsAny(seen));
    }

    [TestMethod]
    public async Task ServeStreamAsync_UnknownService_SendsNoPlantedValue()
    {
        var seen = await CallAsync("/surl.test.Missing/Echo", UnitTestHttpAuthenticationSession.ProceedingEveryRequest, [EchoService.Service]);

        Assert.IsFalse(PlantedPeerSecrets.ContainsAny(seen));
    }

    [TestMethod]
    public async Task ServeStreamAsync_ServiceFailingWithPlantedPathUserAndMessage_SendsNoPlantedValue()
    {
        var failure = new IOException($"{PlantedPeerSecrets.ExceptionMessage} {PlantedPeerSecrets.WindowsPath} {PlantedPeerSecrets.PosixPath} {PlantedPeerSecrets.UserName} {PlantedPeerSecrets.VersionString}");

        var seen = await CallAsync(FaultingPath, UnitTestHttpAuthenticationSession.ProceedingEveryRequest, [FaultingService(failure)]);

        Assert.IsFalse(PlantedPeerSecrets.ContainsAny(seen), "A service's exception text reached the client.");
        Assert.IsGreaterThanOrEqualTo(0, seen.AsSpan().IndexOf("server error"u8), "The call was not answered with the generic server error.");
    }

    [TestMethod]
    public async Task ServeStreamAsync_ServiceFailingWithAFileNotFound_SendsNoPlantedValue()
    {
        var failure = new FileNotFoundException(PlantedPeerSecrets.ExceptionMessage, PlantedPeerSecrets.WindowsPath);

        var seen = await CallAsync(FaultingPath, UnitTestHttpAuthenticationSession.ProceedingEveryRequest, [FaultingService(failure)]);

        Assert.IsFalse(PlantedPeerSecrets.ContainsAny(seen));
    }

    [TestMethod]
    public async Task ServeStreamAsync_MessagePastTheMessageLimit_SendsNoPlantedValue()
    {
        var seen = await CallAsync(EchoPath, UnitTestHttpAuthenticationSession.ProceedingEveryRequest, [EchoService.Service], ExchangeLimits.Default with { MaxMessageBytes = 3 });

        Assert.IsFalse(PlantedPeerSecrets.ContainsAny(seen));
        Assert.IsGreaterThanOrEqualTo(0, seen.AsSpan().IndexOf("message larger than the limit"u8), "The limit refusal was not sent.");
    }

    // Every byte the client receives on the call's stream: the raw frames, the decoded header fields and the body.
    private async Task<byte[]> CallAsync(
        string path,
        UnitTestHttpAuthenticationSession session,
        IReadOnlyList<GrpcService> services,
        ExchangeLimits? limits = null,
        string? basicUser = null)
    {
        var context = new ExchangeContext(
            1,
            new ListenUrl("grpc", "127.0.0.1", 80).WithBoundPort(80),
            new IPEndPoint(IPAddress.Loopback, 80),
            new IPEndPoint(IPAddress.Loopback, 50000),
            new RecordingExchangeLog(),
            new ShortTimersOnlyTimeProvider(),
            TestContext.CancellationToken);
        var callContext = limits is null ? context : context with { Limits = limits };

        var client = new GrpcHttp2TestFrames();
        var login = basicUser is null ? [] : new[] { ("authorization", "Basic " + Convert.ToBase64String(Encoding.ASCII.GetBytes(basicUser + ":pw"))) };
        var connection = new InMemoryConnection([(byte[])[.. Start, .. client.Call(1, path, false, login), .. Data(1, Message(Hi), endStream: true)]]);

        await new Http2ConnectionServer(new GrpcStreamHandler(services, session, callContext), context, connection).ServeAsync();

        var (fields, body, _, _) = Response(connection.WrittenBytes, 1);
        var decoded = Encoding.UTF8.GetBytes(string.Join("\n", fields.Select(field => field.Name + ": " + field.Value)));

        return [.. connection.WrittenBytes, .. decoded, .. body];
    }
}
