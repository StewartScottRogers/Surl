using Surl.Content;
using Surl.HttpMessage;
using Surl.HttpServing;
using Surl.Protocol.Abstractions;
using static Surl.Protocol.Http.HttpServerHarness;

namespace Surl.Protocol.Http;

/// <summary>The file a <c>--vary</c> rule chooses and the event that says so (ADR-0226 decisions 7 and 10).</summary>
public sealed partial class HttpRequestAnswererTests
{
    private const string MobileBody = "Mobile page for a small screen.\n";

    private static readonly ClientHintVariantRule MobileRule = new("/*", "Sec-CH-UA-Mobile", "?1", "mobile.html");

    [TestMethod]
    public async Task AnswerAsync_FieldMatchesARule_ServesTheRulesFileAndItsValidators()
    {
        var (answerer, events) = ClientHintAnswerer(new ClientHintVariantRule("/file.txt", "Sec-CH-UA-Mobile", "?1", "/mobile.html"));

        var answer = await answerer.AnswerAsync(MobileRequest("GET", "/file.txt", "?1"), TestContext.CancellationToken);
        var fallback = await answerer.AnswerAsync(MobileRequest("GET", "/file.txt", "?0"), TestContext.CancellationToken);

        Assert.AreEqual(200, answer.Status.Code);
        Assert.AreEqual(MobileBody.Length.ToString(System.Globalization.CultureInfo.InvariantCulture), answer.Fields.Single(field => field.Key == "Content-Length").Value);
        Assert.AreEqual(FileBody.Length.ToString(System.Globalization.CultureInfo.InvariantCulture), fallback.Fields.Single(field => field.Key == "Content-Length").Value);
        Assert.AreNotEqual(fallback.Fields.Single(field => field.Key == "ETag").Value, answer.Fields.Single(field => field.Key == "ETag").Value);
        CollectionAssert.AreEqual(
            new ClientHintRuleAppliedEvent[]
            {
                new(1, "http", "/file.txt", 1, "Sec-CH-UA-Mobile", "?1", "/mobile.html"),
                new(1, "http", "/file.txt", 0, string.Empty, string.Empty, string.Empty),
            },
            events.Events.OfType<ClientHintRuleAppliedEvent>().ToArray());
    }

    [TestMethod]
    public async Task AnswerAsync_NoFieldSent_ServesThePathsOwnFileAsWithoutRules()
    {
        var (answerer, events) = ClientHintAnswerer(MobileRule);

        var answer = await answerer.AnswerAsync(Request("GET", "/file.txt"), TestContext.CancellationToken);
        var plain = await Answerer().AnswerAsync(Request("GET", "/file.txt"), TestContext.CancellationToken);

        CollectionAssert.AreEqual(plain.Fields.ToArray(), answer.Fields.ToArray());
        Assert.AreEqual(0, Assert.ContainsSingle(events.Events.OfType<ClientHintRuleAppliedEvent>()).RuleNumber);
    }

    [TestMethod]
    public async Task AnswerAsync_RuleOfAnotherPath_PublishesNothingAndServesAsBefore()
    {
        var (answerer, events) = ClientHintAnswerer(new ClientHintVariantRule("/other/*", "Sec-CH-UA-Mobile", "?1", "mobile.html"));

        var answer = await answerer.AnswerAsync(MobileRequest("GET", "/file.txt", "?1"), TestContext.CancellationToken);

        Assert.AreEqual(FileBody.Length.ToString(System.Globalization.CultureInfo.InvariantCulture), answer.Fields.Single(field => field.Key == "Content-Length").Value);
        Assert.IsEmpty(events.Events.OfType<ClientHintRuleAppliedEvent>().ToArray());
    }

    [TestMethod]
    public async Task AnswerAsync_SeveralRules_FirstMatchWinsAndNumbersAreAsGiven()
    {
        var (answerer, events) = ClientHintAnswerer(
            new ClientHintVariantRule("/file.txt", "X-Tenant", "acme", "/missing-first.html"),
            new ClientHintVariantRule("/file.txt", "sec-ch-ua-mobile", "?*", "/mobile.html"),
            new ClientHintVariantRule("/file.txt", "Sec-CH-UA-Mobile", "?1", "/file.txt"));

        var answer = await answerer.AnswerAsync(MobileRequest("GET", "/file.txt", "?1"), TestContext.CancellationToken);

        Assert.AreEqual(MobileBody.Length.ToString(System.Globalization.CultureInfo.InvariantCulture), answer.Fields.Single(field => field.Key == "Content-Length").Value);
        Assert.AreEqual(2, Assert.ContainsSingle(events.Events.OfType<ClientHintRuleAppliedEvent>()).RuleNumber);
    }

    [TestMethod]
    public async Task AnswerAsync_ChosenFileMissing_Is404AndTheEventNamesTheRule()
    {
        var (answerer, events) = ClientHintAnswerer(new ClientHintVariantRule("/file.txt", "Sec-CH-UA-Mobile", "?1", "/typo.html"));

        var answer = await answerer.AnswerAsync(MobileRequest("GET", "/file.txt", "?1"), TestContext.CancellationToken);

        Assert.AreEqual(404, answer.Status.Code);
        Assert.AreEqual("/typo.html", Assert.ContainsSingle(events.Events.OfType<ClientHintRuleAppliedEvent>()).File);
    }

    [TestMethod]
    public async Task AnswerAsync_ConditionalAndRangeRequests_WorkOnTheChosenFile()
    {
        var (answerer, _) = ClientHintAnswerer(new ClientHintVariantRule("/file.txt", "Sec-CH-UA-Mobile", "?1", "/mobile.html"));
        var first = await answerer.AnswerAsync(MobileRequest("GET", "/file.txt", "?1"), TestContext.CancellationToken);
        var eTag = first.Fields.Single(field => field.Key == "ETag").Value;

        var notModified = await answerer.AnswerAsync(MobileRequest("GET", "/file.txt", "?1", Field("If-None-Match", eTag)), TestContext.CancellationToken);
        var ranged = await answerer.AnswerAsync(MobileRequest("GET", "/file.txt", "?1", Field("Range", "bytes=0-5")), TestContext.CancellationToken);
        var head = await answerer.AnswerAsync(MobileRequest("HEAD", "/file.txt", "?1"), TestContext.CancellationToken);

        Assert.AreEqual(304, notModified.Status.Code);
        Assert.AreEqual(206, ranged.Status.Code);
        Assert.AreEqual("6", ranged.Fields.Single(field => field.Key == "Content-Length").Value);
        Assert.AreEqual(eTag, head.Fields.Single(field => field.Key == "ETag").Value);
    }

    [TestMethod]
    public async Task AnswerAsync_RouteAnswers_RuleNeverSeesTheRequest()
    {
        var responses = new ScriptedHttpResponses();
        responses.Add("GET", "/file.txt", 200, "routed", "text/plain", null, null, false);
        var events = new RecordingSurlEventPublisher();
        var answerer = new HttpRequestAnswerer(
            Context(new RecordingExchangeLog(), new FixedTimeProvider(Now), TestContext.CancellationToken) with { Events = events },
            new ContentStore(Root, ClientHintFileSystem(), ContentExposureOptions.ServeEverythingInsideTheRoot),
            new AnonymousAuthenticationPolicy().StartHttpConnection(null),
            scriptedResponses: responses,
            clientHintVariants: new ClientHintVariantRules([MobileRule]));

        var answer = await answerer.AnswerAsync(MobileRequest("GET", "/file.txt", "?1"), TestContext.CancellationToken);

        Assert.AreEqual("routed", System.Text.Encoding.UTF8.GetString(((HttpAnswerBody.Bytes)answer.Body).Content.Span));
        Assert.IsEmpty(events.Events.OfType<ClientHintRuleAppliedEvent>().ToArray());
    }

    [TestMethod]
    public async Task AnswerAsync_LoginRefused_RuleNeverSeesTheRequest()
    {
        var events = new RecordingSurlEventPublisher();
        var policy = new UnitTestAuthenticationPolicy(_ => new HttpAuthenticationVerdict(HttpAuthenticationOutcome.Challenge, [BasicChallenge], null));
        var answerer = new HttpRequestAnswerer(
            Context(new RecordingExchangeLog(), new FixedTimeProvider(Now), TestContext.CancellationToken) with { Events = events },
            new ContentStore(Root, ClientHintFileSystem(), ContentExposureOptions.ServeEverythingInsideTheRoot),
            policy.StartHttpConnection(null),
            clientHintVariants: new ClientHintVariantRules([MobileRule]));

        var answer = await answerer.AnswerAsync(MobileRequest("GET", "/file.txt", "?1"), TestContext.CancellationToken);

        Assert.AreEqual(401, answer.Status.Code);
        Assert.IsEmpty(events.Events.OfType<ClientHintRuleAppliedEvent>().ToArray());
    }

    [TestMethod]
    public async Task AnswerAsync_RuleAfterTheLogin_AppliesToTheLoggedInCaller()
    {
        var events = new RecordingSurlEventPublisher();
        var answerer = new HttpRequestAnswerer(
            Context(new RecordingExchangeLog(), new FixedTimeProvider(Now), TestContext.CancellationToken) with { Events = events },
            new ContentStore(Root, ClientHintFileSystem(), ContentExposureOptions.ServeEverythingInsideTheRoot),
            new UnitTestAuthenticationPolicy(_ => new HttpAuthenticationVerdict(HttpAuthenticationOutcome.Proceed, [], null)).StartHttpConnection(null),
            clientHintVariants: new ClientHintVariantRules([MobileRule]));

        var answer = await answerer.AnswerAsync(MobileRequest("GET", "/file.txt", "?1"), TestContext.CancellationToken);

        Assert.AreEqual(MobileBody.Length.ToString(System.Globalization.CultureInfo.InvariantCulture), answer.Fields.Single(field => field.Key == "Content-Length").Value);
        Assert.AreEqual(1, Assert.ContainsSingle(events.Events.OfType<ClientHintRuleAppliedEvent>()).RuleNumber);
    }

    [TestMethod]
    public async Task AnswerAsync_FileNameWithoutLeadingSlash_IsAContentStorePath()
    {
        var (answerer, _) = ClientHintAnswerer(MobileRule);

        var answer = await answerer.AnswerAsync(MobileRequest("GET", "/file.txt", "?1"), TestContext.CancellationToken);

        Assert.AreEqual(200, answer.Status.Code);
        Assert.AreEqual(MobileBody.Length.ToString(System.Globalization.CultureInfo.InvariantCulture), answer.Fields.Single(field => field.Key == "Content-Length").Value);
    }

    private static UnitTestInMemoryContentFileSystem ClientHintFileSystem() =>
        StandardFileSystem().AddFile(Path.Join(Root, "mobile.html"), Ascii(MobileBody), FileTime.AddHours(1));

    private (HttpRequestAnswerer Answerer, RecordingSurlEventPublisher Events) ClientHintAnswerer(params ClientHintVariantRule[] rules)
    {
        var events = new RecordingSurlEventPublisher();
        var answerer = new HttpRequestAnswerer(
            Context(new RecordingExchangeLog(), new FixedTimeProvider(Now), TestContext.CancellationToken) with { Events = events },
            new ContentStore(Root, ClientHintFileSystem(), ContentExposureOptions.ServeEverythingInsideTheRoot),
            new AnonymousAuthenticationPolicy().StartHttpConnection(null),
            clientHintVariants: new ClientHintVariantRules(rules));

        return (answerer, events);
    }

    private static HttpRequest MobileRequest(string method, string target, string mobile, params KeyValuePair<string, string>[] more) =>
        Request(method, target) with { Fields = [Field("Sec-CH-UA-Mobile", mobile), .. more] };
}
