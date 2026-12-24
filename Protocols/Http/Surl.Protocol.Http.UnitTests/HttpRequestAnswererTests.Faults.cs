using System.Text;
using Surl.Content;
using Surl.HttpMessage;
using Surl.HttpServing;
using Surl.Protocol.Abstractions;
using static Surl.Protocol.Http.HttpServerHarness;

namespace Surl.Protocol.Http;

/// <summary>
/// A fault rule's chosen error (ADR-0124 decision 4, ADR-0134 decision 1), replaying the two
/// requests pinned upstream curl 8.21.0 sent on one connection in <c>Fixtures/fault-503-then-get</c>
/// and the one it sent with <c>--fail</c> in <c>Fixtures/fault-503-fail</c>.
/// </summary>
public sealed partial class HttpRequestAnswererTests
{
    private const string BasicAlice = "Basic YWxpY2U6c2VjcmV0";

    private const string BearerChallenge = "Bearer realm=\"surl\"";

    private const string NegotiateSuccessToken = "Negotiate c3VybA==";

    [TestMethod]
    public async Task ServeAsync_RecordedGetOfAThenB_WithA503RuleOnA_Sends503ThenServesB()
    {
        var rule = new FaultRule("f1", FaultKind.Error) { Scheme = "http", Path = "/a", Reply = "503" };

        var (connection, log, events, plan) = await ServeWithFaultsAsync(RecordedFixture.ReadRequestBytes("fault-503-then-get"), new ScriptedFaultPlan(rule));

        Assert.AreEqual(Latin1(RecordedResponse("fault-503-then-get")), Latin1(connection.WrittenBytes));
        Assert.AreEqual(new FaultAppliedEvent("f1", FaultKind.Error, FaultStage.Command, 1, "/a"), events.Events.OfType<FaultAppliedEvent>().Single());
        Assert.AreEqual(new FaultPoint(FaultStage.Command) { ExchangeId = 1, ListenUrl = "http://127.0.0.1:18050/", Scheme = "http", Path = "/a", Command = "GET", ReadsRequestBody = true, CutsResponseBody = true }, plan.Points[0]);
        Assert.AreEqual("/b", plan.Points[1].Path);
        Assert.Contains("GET /a: answered 503 Service Unavailable by fault rule f1.", log.Notes);
    }

    [TestMethod]
    public async Task ServeAsync_RecordedFailingGet_WithA503Rule_SendsTheResponseCurlExited22On()
    {
        var rule = new FaultRule("f1", FaultKind.Error) { Path = "/a", Reply = "503 Service Unavailable" };

        var (connection, _, _, _) = await ServeWithFaultsAsync(RecordedFixture.ReadRequestBytes("fault-503-fail"), new ScriptedFaultPlan(rule));

        Assert.AreEqual(Latin1(RecordedResponse("fault-503-fail")), Latin1(connection.WrittenBytes));
        Assert.AreEqual("22", Latin1(RecordedFixture.ReadBytes("fault-503-fail", "exitcode.txt")));
    }

    [TestMethod]
    [DataRow("429", "429 Too Many Requests")]
    [DataRow("599", "599 ")]
    [DataRow("500 try later", "500 try later")]
    public async Task AnswerAsync_ChosenStatus_CarriesTheErrorTextsLengthAndKeepsTheConnection(string reply, string statusLine)
    {
        var answerer = FaultAnswerer(new ScriptedFaultPlan(new FaultRule("f1", FaultKind.Error) { Reply = reply }));

        var answer = await answerer.AnswerAsync(Request("GET", "/file.txt?x=1"), TestContext.CancellationToken);

        Assert.AreEqual(statusLine, $"{answer.Status.Code} {answer.Status.ReasonPhrase}");
        Assert.IsFalse(answer.IsRefusal);
        Assert.AreEqual(new KeyValuePair<string, string>("Content-Length", HttpErrorText.BytesOf(answer.Status).Length.ToString(System.Globalization.CultureInfo.InvariantCulture)), answer.Fields[^1]);
    }


    [TestMethod]
    public async Task AnswerAsync_ChosenErrorWithBody_SendsThatTextAsPlainTextWithItsLength()
    {
        var answerer = FaultAnswerer(new ScriptedFaultPlan(new FaultRule("f1", FaultKind.Error) { Reply = "503", Body = "back soon é" }));

        var answer = await answerer.AnswerAsync(Request("GET", "/file.txt"), TestContext.CancellationToken);

        var expected = Encoding.UTF8.GetBytes("back soon é");
        CollectionAssert.AreEqual(expected, ((HttpAnswerBody.Bytes)answer.Body).Content.ToArray());
        Assert.AreEqual("text/plain; charset=utf-8", answer.Fields.Single(field => field.Key == "Content-Type").Value);
        Assert.AreEqual(expected.Length.ToString(System.Globalization.CultureInfo.InvariantCulture), answer.Fields.Single(field => field.Key == "Content-Length").Value);
    }

    [TestMethod]
    public async Task AnswerAsync_ChosenErrorWithBodyOnAHead_SendsTheLengthAndNoBody()
    {
        var answerer = FaultAnswerer(new ScriptedFaultPlan(new FaultRule("f1", FaultKind.Error) { Reply = "503", Body = "back soon" }));

        var answer = await answerer.AnswerAsync(Request("HEAD", "/file.txt"), TestContext.CancellationToken);

        Assert.AreEqual(HttpAnswerBody.None, answer.Body);
        Assert.AreEqual("9", answer.Fields.Single(field => field.Key == "Content-Length").Value);
    }

    [TestMethod]
    public async Task AnswerAsync_ChosenErrorForARequestWithABody_IsARefusalThatLeavesTheBodyUnread()
    {
        var log = new RecordingExchangeLog();
        var answerer = FaultAnswerer(new ScriptedFaultPlan(new FaultRule("f1", FaultKind.Error) { Command = "POST", Reply = "503" }), log: log);

        var answer = await answerer.AnswerAsync(Request("POST", "/file.txt", new UnitTestRequestBody(isReadable: true, isAnnounced: true)), TestContext.CancellationToken);

        Assert.AreEqual(HttpStatus.ServiceUnavailable, answer.Status);
        Assert.IsTrue(answer.IsRefusal);
        Assert.Contains("POST /file.txt: fault rule f1 chose the error, and the body announced was not read; answered 503 and closed.", log.Notes);
    }

    [TestMethod]
    public async Task AnswerAsync_ChosenErrorOfALimitsStatus_AsksForNoWriteDeadline()
    {
        var answerer = FaultAnswerer(new ScriptedFaultPlan(new FaultRule("f1", FaultKind.Error) { Command = "POST", Reply = "413" }));

        var answer = await answerer.AnswerAsync(Request("POST", "/file.txt", new UnitTestRequestBody(isReadable: true, isAnnounced: true)), TestContext.CancellationToken);

        Assert.IsTrue(answer.IsRefusal);
        Assert.IsFalse(answer.AsksForWriteDeadline);
    }

    [TestMethod]
    [DataRow("399")]
    [DataRow("600")]
    [DataRow("503 ")]
    [DataRow("503 bad\rphrase")]
    [DataRow("five hundred")]
    [DataRow("1234567890")]
    [DataRow(null)]
    public async Task AnswerAsync_ChosenErrorThatDoesNotFit_IsServedAsWithoutItAndNoted(string? reply)
    {
        var log = new RecordingExchangeLog();
        var events = new RecordingSurlEventPublisher();
        var answerer = FaultAnswerer(new ScriptedFaultPlan(new FaultRule("f1", FaultKind.Error) { Reply = reply }), events, log);

        var answer = await answerer.AnswerAsync(Request("GET", "/file.txt"), TestContext.CancellationToken);

        Assert.AreEqual(HttpStatus.Ok, answer.Status);
        Assert.IsEmpty(events.Events.ToList());
        Assert.Contains("GET /file.txt: fault rule f1's reply does not fit the HTTP error shape; answered as without it.", log.Notes);
    }

    [TestMethod]
    public async Task AnswerAsync_OtherKindAtTheCommandStage_IsNotAppliedAndIsNoted()
    {
        var log = new RecordingExchangeLog();
        var answerer = FaultAnswerer(new ScriptedFaultPlan(new FaultRule("f1", FaultKind.OutOfSpace) { Stage = FaultStage.Command }), log: log);

        var answer = await answerer.AnswerAsync(Request("GET", "/file.txt"), TestContext.CancellationToken);

        Assert.AreEqual(HttpStatus.Ok, answer.Status);
        Assert.Contains("GET /file.txt: fault rule f1 asks for OutOfSpace at the command stage, which this server does not apply; answered as without it.", log.Notes);
    }

    [TestMethod]
    public async Task AnswerAsync_DropRuleAtTheCommandStage_AnswersWithAnAnswerThatDropsTheExchange()
    {
        var events = new RecordingSurlEventPublisher();
        var answerer = FaultAnswerer(new ScriptedFaultPlan(new FaultRule("f1", FaultKind.Drop) { Stage = FaultStage.Command }), events);

        var answer = await answerer.AnswerAsync(Request("GET", "/file.txt"), TestContext.CancellationToken);

        Assert.IsTrue(answer.DropsExchange);
        Assert.AreEqual(new FaultAppliedEvent("f1", FaultKind.Drop, FaultStage.Command, 1, "/file.txt"), events.Events.OfType<FaultAppliedEvent>().Single());
    }

    [TestMethod]
    public async Task ServeAsync_DelayRuleAtTheCommandStage_HoldsTheRequestForItsMillisecondsThenAnswersAsWithoutIt()
    {
        var rule = new FaultRule("f1", FaultKind.Delay) { Stage = FaultStage.Command, DelayMilliseconds = 500 };
        var time = new ManualTimeProvider(Now);
        var idleClock = new RecordingIdleClock();
        var request = Ascii("GET /file.txt HTTP/1.1\r\nHost: 127.0.0.1:18050\r\nConnection: close\r\n\r\n");

        var serving = ServeWithFaultsAsync(request, new ScriptedFaultPlan(rule), time: time, idleClock: idleClock, clientStays: true);
        await idleClock.FirstPause;
        var completedWhileHeld = serving.IsCompleted;
        time.Advance(TimeSpan.FromMilliseconds(499));
        var completedEarly = serving.IsCompleted;
        time.Advance(TimeSpan.FromMilliseconds(1));
        var (connection, _, events, _) = await serving;

        Assert.IsFalse(completedWhileHeld);
        Assert.IsFalse(completedEarly);
        Assert.StartsWith("HTTP/1.1 200 OK\r\n", Latin1(connection.WrittenBytes));
        Assert.IsFalse(idleClock.IsPaused);
        Assert.AreEqual(new FaultAppliedEvent("f1", FaultKind.Delay, FaultStage.Command, 1, "/file.txt"), events.Events.OfType<FaultAppliedEvent>().Single());
    }

    [TestMethod]
    public async Task ServeAsync_DelayRuleAtTheCommandStage_EndsWhenTheClientHalfClosesWithoutTheClockAdvancing()
    {
        var rule = new FaultRule("f1", FaultKind.Delay) { Stage = FaultStage.Command, DelayMilliseconds = 600000 };
        var request = Ascii("GET /file.txt HTTP/1.1\r\nHost: 127.0.0.1:18050\r\nConnection: close\r\n\r\n");

        var (connection, log, _, _) = await ServeWithFaultsAsync(request, new ScriptedFaultPlan(rule));

        Assert.Contains("Exchange 1: the client closed the connection during the hold by fault rule f1.", log.Notes);
        Assert.AreEqual(0, connection.WrittenBytes.Length);
        Assert.IsTrue(connection.Aborted);
    }

    [TestMethod]
    public async Task ServeAsync_DelayRuleAtTheCommandStage_SendsNothingWhenTheClientResetsDuringTheHold()
    {
        var rule = new FaultRule("f1", FaultKind.Delay) { Stage = FaultStage.Command, DelayMilliseconds = 600000 };
        var request = Ascii("GET /file.txt HTTP/1.1\r\nHost: 127.0.0.1:18050\r\n\r\n");

        var (connection, log, _, _) = await ServeWithFaultsAsync(request, new ScriptedFaultPlan(rule), clientResets: true);

        Assert.Contains("Exchange 1: the client reset the connection during the hold by fault rule f1.", log.Notes);
        Assert.AreEqual(0, connection.WrittenBytes.Length);
        Assert.IsTrue(connection.Aborted);
    }

    [TestMethod]
    public async Task ServeAsync_DropRuleAtTheCommandStage_AbortsTheConnectionBeforeAnyByteOfTheAnswer()
    {
        var rule = new FaultRule("f1", FaultKind.Drop) { Stage = FaultStage.Command };
        var request = Ascii("GET /file.txt HTTP/1.1\r\nHost: 127.0.0.1:18050\r\n\r\n");

        var (connection, _, events, _) = await ServeWithFaultsAsync(request, new ScriptedFaultPlan(rule));

        Assert.IsTrue(connection.Aborted);
        Assert.AreEqual(0, connection.WrittenBytes.Length);
        Assert.AreEqual(new FaultAppliedEvent("f1", FaultKind.Drop, FaultStage.Command, 1, "/file.txt"), events.Events.OfType<FaultAppliedEvent>().Single());
    }
    [TestMethod]
    public async Task ServeAsync_ChosenErrorScopedToAlice_FiresOnlyOnceAliceLoggedIn()
    {
        var rule = new FaultRule("f1", FaultKind.Error) { Account = "alice", Reply = "503" };
        var policy = new UnitTestAuthenticationPolicy(request => request.Fields.Any(field => field.Key == "Authorization")
            ? new HttpAuthenticationVerdict(HttpAuthenticationOutcome.Proceed, [], "alice")
            : new HttpAuthenticationVerdict(HttpAuthenticationOutcome.Challenge, ["Basic realm=\"surl\""], null));
        var request = Ascii(
            "GET /file.txt HTTP/1.1\r\nHost: 127.0.0.1:18050\r\n\r\n"
            + $"GET /file.txt HTTP/1.1\r\nHost: 127.0.0.1:18050\r\nAuthorization: {BasicAlice}\r\n\r\n");

        var (connection, _, events, plan) = await ServeWithFaultsAsync(request, new ScriptedFaultPlan(rule), policy);

        var written = Latin1(connection.WrittenBytes);
        Assert.StartsWith("HTTP/1.1 401 Unauthorized\r\n", written);
        Assert.Contains("\r\n\r\n401 Unauthorized\nHTTP/1.1 503 Service Unavailable\r\n", written);
        Assert.AreEqual("alice", plan.Points.Single().Account);
        Assert.HasCount(1, events.Events.OfType<FaultAppliedEvent>().ToList());
    }

    [TestMethod]
    public async Task AnswerAsync_PutWhoseLoginBindsTheBody_IsAskedOnlyOnceTheBodyCheckAcceptsAndStoresNothing()
    {
        var (fileSystem, store) = UploadStore();
        var bodyCheck = new UnitTestRequestBodyCheck(_ => new HttpAuthenticationVerdict(HttpAuthenticationOutcome.Proceed, [], "alice"));
        var plan = new ScriptedFaultPlan(new FaultRule("f1", FaultKind.Error) { Account = "alice", Reply = "507" });
        var answerer = new HttpRequestAnswerer(
            Context(new RecordingExchangeLog(), new FixedTimeProvider(Now), TestContext.CancellationToken) with { Faults = plan },
            store,
            BodyBoundLogin(bodyCheck).StartHttpConnection(null));

        var answer = await answerer.AnswerAsync(Request("PUT", "/up.bin", new UnitTestCopyingRequestBody(Encoding.ASCII.GetBytes("abc"))), TestContext.CancellationToken);

        Assert.AreEqual(507, answer.Status.Code);
        Assert.AreEqual("alice", plan.Points.Single().Account);
        Assert.AreEqual(ContentEntryKind.None, fileSystem.GetEntryKind(Path.Join(UploadRoot, "up.bin")));
    }

    [TestMethod]
    public async Task ServeAsync_Chosen401ForARequestABearerLoginLetIn_SendsTheSessionsChallengesInOrder()
    {
        var rule = new FaultRule("f1", FaultKind.Error) { Path = "/file.txt", Reply = "401" };
        var policy = LetInOffering([BearerChallenge, BasicChallenge]);
        var request = Ascii("GET /file.txt HTTP/1.1\r\nHost: 127.0.0.1:18050\r\nAuthorization: Bearer tok\r\nConnection: close\r\n\r\n");

        var (connection, _, _, _) = await ServeWithFaultsAsync(request, new ScriptedFaultPlan(rule), policy);

        var written = Latin1(connection.WrittenBytes);
        Assert.StartsWith("HTTP/1.1 401 Unauthorized\r\n", written);
        Assert.Contains($"\r\nWWW-Authenticate: {BearerChallenge}\r\nWWW-Authenticate: {BasicChallenge}\r\n", written);
    }

    [TestMethod]
    public async Task AnswerAsync_Chosen401WhenTheSessionOffersNoChallenge_SendsNoneAndNotesIt()
    {
        var log = new RecordingExchangeLog();
        var answerer = FaultAnswerer(new ScriptedFaultPlan(new FaultRule("f1", FaultKind.Error) { Reply = "401" }), log: log);

        var answer = await answerer.AnswerAsync(Request("GET", "/file.txt"), TestContext.CancellationToken);

        Assert.AreEqual(401, answer.Status.Code);
        Assert.IsEmpty(WwwAuthenticateValuesOf(answer));
        Assert.Contains("fault rule f1 chose 401, and the server offers no challenge on this connection", log.Notes);
    }

    [TestMethod]
    public async Task AnswerAsync_Chosen403_CarriesNoChallenge()
    {
        var log = new RecordingExchangeLog();
        var answerer = FaultAnswerer(
            new ScriptedFaultPlan(new FaultRule("f1", FaultKind.Error) { Reply = "403" }), log: log, policy: LetInOffering([BearerChallenge, BasicChallenge]));

        var answer = await answerer.AnswerAsync(Request("GET", "/file.txt"), TestContext.CancellationToken);

        Assert.AreEqual(403, answer.Status.Code);
        Assert.IsEmpty(WwwAuthenticateValuesOf(answer));
        Assert.DoesNotContain(note => note.Contains("offers no challenge", StringComparison.Ordinal), log.Notes);
    }

    [TestMethod]
    public async Task AnswerAsync_Chosen401ForARequestWithAnUnreadBody_IsARefusalCarryingTheChallenges()
    {
        var answerer = FaultAnswerer(
            new ScriptedFaultPlan(new FaultRule("f1", FaultKind.Error) { Reply = "401" }), policy: LetInOffering([BearerChallenge, BasicChallenge]));

        var answer = await answerer.AnswerAsync(Request("POST", "/file.txt", new UnitTestRequestBody(isReadable: true, isAnnounced: true)), TestContext.CancellationToken);

        Assert.AreEqual(401, answer.Status.Code);
        Assert.IsTrue(answer.IsRefusal);
        CollectionAssert.AreEqual(new[] { BearerChallenge, BasicChallenge }, WwwAuthenticateValuesOf(answer));
    }

    [TestMethod]
    public async Task AnswerAsync_Chosen401ForALoginWhoseVerdictCarriedASuccessToken_SendsTheSessionsChallengesInstead()
    {
        var log = new RecordingExchangeLog();
        var answerer = FaultAnswerer(
            new ScriptedFaultPlan(new FaultRule("f1", FaultKind.Error) { Reply = "401" }), log: log, policy: LetInOffering([BearerChallenge, BasicChallenge], NegotiateSuccessToken));

        var answer = await answerer.AnswerAsync(Request("GET", "/file.txt"), TestContext.CancellationToken);

        Assert.AreEqual(401, answer.Status.Code);
        CollectionAssert.AreEqual(new[] { BearerChallenge, BasicChallenge }, WwwAuthenticateValuesOf(answer));
        Assert.DoesNotContain(note => note.Contains("offers no challenge", StringComparison.Ordinal), log.Notes);
    }

    [TestMethod]
    public async Task AnswerAsync_Chosen503ForALoginWhoseVerdictCarriedASuccessToken_KeepsTheToken()
    {
        var answerer = FaultAnswerer(
            new ScriptedFaultPlan(new FaultRule("f1", FaultKind.Error) { Reply = "503" }), policy: LetInOffering([BearerChallenge, BasicChallenge], NegotiateSuccessToken));

        var answer = await answerer.AnswerAsync(Request("GET", "/file.txt"), TestContext.CancellationToken);

        Assert.AreEqual(503, answer.Status.Code);
        CollectionAssert.AreEqual(new[] { NegotiateSuccessToken }, WwwAuthenticateValuesOf(answer));
    }

    [TestMethod]
    public async Task AnswerAsync_Chosen401WithItsOwnReasonPhraseOfferingOnlyNtlmAndNegotiate_IsJudgedToOfferOnlyConnectionBoundLogins()
    {
        var answerer = FaultAnswerer(
            new ScriptedFaultPlan(new FaultRule("f1", FaultKind.Error) { Reply = "401 token expired" }), policy: LetInOffering(["NTLM", "Negotiate"]));

        var answer = await answerer.AnswerAsync(Request("GET", "/file.txt"), TestContext.CancellationToken);

        Assert.AreEqual("token expired", answer.Status.ReasonPhrase);
        CollectionAssert.AreEqual(new[] { "NTLM", "Negotiate" }, WwwAuthenticateValuesOf(answer));
        Assert.IsTrue(ConnectionBoundLogins.AreTheOnlyLoginsOfferedBy(answer));
    }

    // Every request is let in as alice, the verdict carrying the given login success tokens, which are
    // not challenges; the session offers the given challenges.
    private static UnitTestAuthenticationPolicy LetInOffering(IReadOnlyList<string> offered, params string[] successTokens) =>
        new(_ => new HttpAuthenticationVerdict(HttpAuthenticationOutcome.Proceed, successTokens, "alice")) { OfferedChallenges = offered };

    // The answer's WWW-Authenticate values, in order: challenges, or a let-in verdict's success token.
    private static string[] WwwAuthenticateValuesOf(HttpAnswer answer) =>
        answer.Fields.Where(field => field.Key == "WWW-Authenticate").Select(field => field.Value).ToArray();

    private HttpRequestAnswerer FaultAnswerer(ScriptedFaultPlan plan, RecordingSurlEventPublisher? events = null, RecordingExchangeLog? log = null, IAuthenticationPolicy? policy = null)
    {
        var contentStore = new ContentStore(Root, StandardFileSystem(), ContentExposureOptions.ServeEverythingInsideTheRoot);
        var context = Context(log ?? new RecordingExchangeLog(), new FixedTimeProvider(Now), TestContext.CancellationToken) with
        {
            Faults = plan,
            Events = events ?? new RecordingSurlEventPublisher(),
        };

        return new HttpRequestAnswerer(context, contentStore, (policy ?? new AnonymousAuthenticationPolicy()).StartHttpConnection(null));
    }

    private async Task<(InMemoryConnection Connection, RecordingExchangeLog Log, RecordingSurlEventPublisher Events, ScriptedFaultPlan Plan)> ServeWithFaultsAsync(
        byte[] request, ScriptedFaultPlan plan, IAuthenticationPolicy? policy = null, ManualTimeProvider? time = null, RecordingIdleClock? idleClock = null, bool clientStays = false, bool clientResets = false)
    {
        var fileSystem = StandardFileSystem().AddFile(Path.Join(Root, "b"), Ascii(FileBody), FileTime);
        var store = new ContentStore(Root, fileSystem, ContentExposureOptions.ServeEverythingInsideTheRoot);
        var connection = new InMemoryConnection(RecordedFixture.Whole(request), peerResetsWhenExhausted: clientResets);
        var log = new RecordingExchangeLog();
        var events = new RecordingSurlEventPublisher();
        var context = Context(log, time ?? new ManualTimeProvider(Now), TestContext.CancellationToken) with { Faults = plan, Events = events, IdleClock = idleClock ?? (IIdleClock)NoIdleClock.Instance };

        await new HttpProtocolServer(store, policy ?? new AnonymousAuthenticationPolicy()).ServeAsync(clientStays ? new UnwatchedInMemoryConnection(connection) : connection, context);

        return (connection, log, events, plan);
    }
}
