using System.Net;
using System.Text;
using Surl.Http2;
using Surl.Protocol.Abstractions;
using static Surl.Extended.Protocol.Grpc.GrpcHttp2TestFrames;

namespace Surl.Extended.Protocol.Grpc;

/// <summary>
/// The methods a test scripts (ADR-0116 amendment 3): the book that holds them, and the handler answering a gRPC-Web call to one
/// through <see cref="Http2ConnectionServer"/>, with frames written by hand from PROTOCOL-WEB (message frame flag 0, trailers
/// frame flag 0x80, lower-case <c>grpc-status</c> lines ending CRLF).
/// </summary>
[TestClass]
public sealed class GrpcScriptedMethodsTests
{
    private const string SayHelloPath = "/greet.v1.Greeter/SayHello";

    // HelloReply { message = "Hello, Ada." }: field 1, length 11.
    private static readonly byte[] HelloAda = [0x0A, 0x0B, .. "Hello, Ada."u8];

    private static readonly byte[] OkTrailersFrame = [0x80, 0x00, 0x00, 0x00, 0x10, .. "grpc-status: 0\r\n"u8];

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public async Task ServeStreamAsync_ScriptedMethod_RepliesTheConfiguredMessageFrameThenAnOkTrailersFrame()
    {
        var scripted = new GrpcScriptedMethods();
        scripted.Add("greet.v1.Greeter", "SayHello", HelloAda, 0, null, keepOnReset: false);

        var (_, body, ended, _) = await CallAsync(scripted, SayHelloPath);

        CollectionAssert.AreEqual((byte[])[.. Message(HelloAda), .. OkTrailersFrame], body);
        Assert.IsTrue(ended);
    }

    [TestMethod]
    public async Task ServeStreamAsync_ScriptedMethodWithNoMessageAndStatusOk_RepliesOneEmptyMessage()
    {
        var scripted = new GrpcScriptedMethods();
        scripted.Add("greet.v1.Greeter", "SayHello", null, 0, null, keepOnReset: false);

        var (_, body, _, _) = await CallAsync(scripted, SayHelloPath);

        CollectionAssert.AreEqual((byte[])[0x00, 0x00, 0x00, 0x00, 0x00, .. OkTrailersFrame], body);
    }

    [TestMethod]
    public async Task ServeStreamAsync_ScriptedMethodWithAFailingStatus_IsTrailersOnlyWithTheChosenStatusAndMessage()
    {
        var scripted = new GrpcScriptedMethods();
        scripted.Add("greet.v1.Greeter", "SayHello", null, 3, "name is required", keepOnReset: false);

        var (fields, body, ended, _) = await CallAsync(scripted, SayHelloPath);

        StringAssert.Contains(Text(fields), "grpc-status: 3\ngrpc-message: name is required");
        Assert.IsEmpty(body);
        Assert.IsTrue(ended);
    }

    [TestMethod]
    public async Task ServeStreamAsync_ScriptedMethodWithAMessageAndAFailingStatus_RepliesTheMessageThenTheStatusInTheTrailersFrame()
    {
        var scripted = new GrpcScriptedMethods();
        scripted.Add("greet.v1.Greeter", "SayHello", HelloAda, 9, "late", keepOnReset: false);

        var (_, body, _, _) = await CallAsync(scripted, SayHelloPath);

        // "grpc-status: 9\r\n" is 16 bytes and "grpc-message: late\r\n" is 20, so the length is 36 = 0x24.
        byte[] trailers = [0x80, 0x00, 0x00, 0x00, 0x24, .. "grpc-status: 9\r\ngrpc-message: late\r\n"u8];
        CollectionAssert.AreEqual((byte[])[.. Message(HelloAda), .. trailers], body);
    }

    [TestMethod]
    public async Task ServeStreamAsync_UnscriptedMethodOfAScriptedService_IsUnknownMethod()
    {
        var scripted = new GrpcScriptedMethods();
        scripted.Add("greet.v1.Greeter", "SayHello", HelloAda, 0, null, keepOnReset: false);

        var (fields, _, _, _) = await CallAsync(scripted, "/greet.v1.Greeter/Wave");

        StringAssert.Contains(Text(fields), "grpc-status: 12\ngrpc-message: unknown method");
    }

    [TestMethod]
    public async Task ServeStreamAsync_ServiceNeitherScriptedNorBuiltIn_IsUnknownService()
    {
        var scripted = new GrpcScriptedMethods();
        scripted.Add("greet.v1.Greeter", "SayHello", HelloAda, 0, null, keepOnReset: false);

        var (fields, _, _, _) = await CallAsync(scripted, "/other.v1.Thing/Do");

        StringAssert.Contains(Text(fields), "grpc-status: 12\ngrpc-message: unknown service");
    }

    [TestMethod]
    public async Task ServeStreamAsync_ScriptedMethodOfABuiltInService_AnswersBeforeTheBuiltInOne()
    {
        var scripted = new GrpcScriptedMethods();
        scripted.Add("surl.test.Echo", "Echo", HelloAda, 0, null, keepOnReset: false);

        var (_, body, _, _) = await CallAsync(scripted, "/surl.test.Echo/Echo");

        CollectionAssert.AreEqual((byte[])[.. Message(HelloAda), .. OkTrailersFrame], body);
    }

    [TestMethod]
    public async Task ServeStreamAsync_AMethodAddedAfterTheConnectionOpened_IsAnsweredAtTheNextCall()
    {
        var scripted = new GrpcScriptedMethods();
        var handler = Handler(scripted);
        scripted.Add("greet.v1.Greeter", "SayHello", HelloAda, 0, null, keepOnReset: false);

        var (_, body, _, _) = await CallAsync(handler, SayHelloPath);

        CollectionAssert.AreEqual((byte[])[.. Message(HelloAda), .. OkTrailersFrame], body);
    }

    [TestMethod]
    public void Add_ASecondMethodOfTheSameName_ReplacesTheFirstInPlace()
    {
        var scripted = new GrpcScriptedMethods();
        scripted.Add("a.B", "One", [1], 0, null, keepOnReset: false);
        scripted.Add("a.B", "Two", [2], 0, null, keepOnReset: false);

        scripted.Add("a.B", "One", [3], 5, "gone", keepOnReset: true);

        CollectionAssert.AreEqual(new[] { "a.B/One", "a.B/Two" }, scripted.Methods.Select(method => method.Id).ToArray());
        CollectionAssert.AreEqual(new byte[] { 3 }, scripted.Methods[0].Reply);
        Assert.AreEqual(new GrpcStatus(GrpcStatusCode.NotFound, "gone"), scripted.Methods[0].Status);
        Assert.IsTrue(scripted.Methods[0].KeepOnReset);
    }

    [TestMethod]
    public void Add_NoMessageAndAFailingStatus_HoldsNoReplyMessage()
    {
        var scripted = new GrpcScriptedMethods();

        var method = scripted.Add("a.B", "One", null, 3, null, keepOnReset: false);

        Assert.IsNull(method.Reply);
    }

    [TestMethod]
    public void Add_TheMessageGivenIsCopied()
    {
        var scripted = new GrpcScriptedMethods();
        var message = new byte[] { 1, 2 };

        var method = scripted.Add("a.B", "One", message, 0, null, keepOnReset: false);
        message[0] = 9;

        CollectionAssert.AreEqual(new byte[] { 1, 2 }, method.Reply);
    }

    [TestMethod]
    [DataRow("", "M")]
    [DataRow("a b", "M")]
    [DataRow("a/b", "M")]
    [DataRow("a.B", "")]
    [DataRow("a.B", "M.x")]
    [DataRow("a.B", "M/x")]
    public void Add_ANameThatIsNotOne_IsRefusedNamingTheArgument(string service, string method)
    {
        var scripted = new GrpcScriptedMethods();

        var refusal = Assert.ThrowsExactly<ArgumentException>(() => scripted.Add(service, method, null, 0, null, keepOnReset: false));

        Assert.IsTrue(refusal.ParamName is "service" or "method");
        Assert.IsEmpty(scripted.Methods);
    }

    [TestMethod]
    public void Add_ANameOver255Characters_IsRefused()
    {
        var scripted = new GrpcScriptedMethods();

        Assert.ThrowsExactly<ArgumentException>(() => scripted.Add(new string('a', 256), "M", null, 0, null, keepOnReset: false));
        scripted.Add(new string('a', 255), "M", null, 0, null, keepOnReset: false);
    }

    [TestMethod]
    public void Add_ANullName_IsANullArgumentException()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => new GrpcScriptedMethods().Add(null!, "M", null, 0, null, keepOnReset: false));
    }

    [TestMethod]
    [DataRow(-1)]
    [DataRow(17)]
    public void Add_AStatusCodeOutsideZeroToSixteen_IsRefused(int statusCode)
    {
        var refusal = Assert.ThrowsExactly<ArgumentException>(() => new GrpcScriptedMethods().Add("a.B", "M", null, statusCode, null, keepOnReset: false));

        Assert.AreEqual("statusCode", refusal.ParamName);
    }

    [TestMethod]
    public void Add_AMessageWithStatusOk_IsRefusedAndOneOver1024CharactersToo()
    {
        var scripted = new GrpcScriptedMethods();

        Assert.ThrowsExactly<ArgumentException>(() => scripted.Add("a.B", "M", null, 0, "text", keepOnReset: false));
        Assert.ThrowsExactly<ArgumentException>(() => scripted.Add("a.B", "M", null, 2, new string('x', 1025), keepOnReset: false));
        scripted.Add("a.B", "M", null, 2, new string('x', 1024), keepOnReset: false);
    }

    [TestMethod]
    public void Add_AReplyPastOneMebibyte_IsRefusedAndOneMebibyteIsKept()
    {
        var scripted = new GrpcScriptedMethods();

        var refusal = Assert.ThrowsExactly<ArgumentException>(() => scripted.Add("a.B", "M", new byte[GrpcScriptedMethods.MaxReplyBytes + 1], 0, null, keepOnReset: false));

        Assert.AreEqual("reply", refusal.ParamName);
        scripted.Add("a.B", "M", new byte[GrpcScriptedMethods.MaxReplyBytes], 0, null, keepOnReset: false);
    }

    [TestMethod]
    public void Add_PastTheMostMethods_IsRefusedButAReplacementStillWorks()
    {
        var scripted = new GrpcScriptedMethods();
        for (var number = 0; number < GrpcScriptedMethods.MaxMethods; number++)
        {
            scripted.Add("a.B", "M" + number, null, 0, null, keepOnReset: false);
        }

        Assert.ThrowsExactly<ArgumentException>(() => scripted.Add("a.B", "Over", null, 0, null, keepOnReset: false));
        scripted.Add("a.B", "M0", [1], 0, null, keepOnReset: false);
        Assert.HasCount(GrpcScriptedMethods.MaxMethods, scripted.Methods);
    }

    [TestMethod]
    public void Find_AndHasService_AnswerOnlyForWhatIsScripted()
    {
        var scripted = new GrpcScriptedMethods();
        scripted.Add("a.B", "M", null, 0, null, keepOnReset: false);

        Assert.AreEqual("M", scripted.Find("a.B", "M")?.Name);
        Assert.IsNull(scripted.Find("a.B", "N"));
        Assert.IsNull(scripted.Find("a.C", "M"));
        Assert.IsTrue(scripted.HasService("a.B"));
        Assert.IsFalse(scripted.HasService("a.C"));
    }

    [TestMethod]
    public void Reset_DropsTheMethodsNotKept()
    {
        var scripted = new GrpcScriptedMethods();
        scripted.Add("a.B", "Dropped", null, 0, null, keepOnReset: false);
        scripted.Add("a.B", "Kept", null, 0, null, keepOnReset: true);

        scripted.Reset();

        CollectionAssert.AreEqual(new[] { "a.B/Kept" }, scripted.Methods.Select(method => method.Id).ToArray());
    }

    [TestMethod]
    public void TakeSnapshot_Restore_PutsBackWhatWasHeldAndCountsTheReplyBytes()
    {
        var scripted = new GrpcScriptedMethods();
        scripted.Add("a.B", "One", [1, 2, 3], 0, null, keepOnReset: false);
        scripted.Add("a.B", "Two", null, 3, null, keepOnReset: false);
        var (restore, byteCount) = scripted.TakeSnapshot();
        scripted.Reset();
        scripted.Add("a.B", "Other", null, 0, null, keepOnReset: false);

        restore();

        Assert.AreEqual(3, byteCount);
        CollectionAssert.AreEqual(new[] { "a.B/One", "a.B/Two" }, scripted.Methods.Select(method => method.Id).ToArray());
    }

    private async Task<(IReadOnlyList<Hpack.HpackHeaderField> Fields, byte[] Body, bool Ended, uint? ResetCode)> CallAsync(GrpcScriptedMethods scripted, string path) =>
        await CallAsync(Handler(scripted), path);

    private async Task<(IReadOnlyList<Hpack.HpackHeaderField> Fields, byte[] Body, bool Ended, uint? ResetCode)> CallAsync(GrpcStreamHandler handler, string path)
    {
        var client = new GrpcHttp2TestFrames();
        var connection = new InMemoryConnection(
        [
            (byte[])
            [
                .. Start,
                .. client.Request(1, "POST", path, endStream: false, ("content-type", "application/grpc-web+proto")),
                .. Data(1, Message([0x0A, 0x03, .. "Ada"u8]), endStream: true),
            ],
        ]);

        await new Http2ConnectionServer(handler, Context(), connection).ServeAsync();

        return Response(connection.WrittenBytes, 1);
    }

    private GrpcStreamHandler Handler(GrpcScriptedMethods scripted) =>
        new([EchoService.Service], UnitTestHttpAuthenticationSession.ProceedingEveryRequest, Context(), scripted);

    private ExchangeContext Context() => new(
        1,
        new ListenUrl("grpc", "127.0.0.1", 80).WithBoundPort(80),
        new IPEndPoint(IPAddress.Loopback, 80),
        new IPEndPoint(IPAddress.Loopback, 50000),
        new RecordingExchangeLog(),
        new ShortTimersOnlyTimeProvider(),
        TestContext.CancellationToken);
}
