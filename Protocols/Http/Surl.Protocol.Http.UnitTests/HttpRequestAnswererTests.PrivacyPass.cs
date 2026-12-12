using System.Security.Cryptography;
using System.Text;
using Surl.Content;
using Surl.Cryptography.BlindRsa;
using Surl.HttpMessage;
using Surl.HttpServing;
using Surl.PrivacyPass;
using Surl.Protocol.Abstractions;
using static Surl.Protocol.Http.HttpServerHarness;

namespace Surl.Protocol.Http;

/// <summary>The Privacy Pass issuer (ADR-0224 decision 3): the directory before the login, issuance on the request path after it.</summary>
public sealed partial class HttpRequestAnswererTests
{
    private const string TokenRequestType = "application/private-token-request";

    private static byte[] PrivacyPassRequestBytes(TokenKey key, string path = "/hello.txt")
    {
        Assert.IsTrue(TokenChallengeBuilder.TryBuild("issuer.example", path, "origin.example", out var challenge));

        return new PrivacyPassTokenRequester(new SeededPrivacyPassRandom(7, "client")).BeginIssuance(challenge!, key).Request.Encode();
    }

    private static HttpRequest PrivacyPassPost(byte[] body, string contentType = TokenRequestType, string? accept = null, string target = "/privacy-pass/token-request")
    {
        List<(string Name, string Value)> fields = [];
        if (contentType.Length > 0)
        {
            fields.Add(("Content-Type", contentType));
        }

        if (accept is not null)
        {
            fields.Add(("Accept", accept));
        }

        return OtlpRequest("POST", target, body, [.. fields]);
    }

    private HttpRequestAnswerer PrivacyPassAnswerer(PrivacyPassIssuerEndpoint? endpoint, ScriptedFaultPlan? plan = null, IAuthenticationPolicy? policy = null, ScriptedHttpResponses? routes = null, RecordingExchangeLog? log = null, RecordingSurlEventPublisher? events = null)
    {
        var contentStore = new ContentStore(Root, StandardFileSystem(), ContentExposureOptions.ServeEverythingInsideTheRoot);
        var context = Context(log ?? new RecordingExchangeLog(), new FixedTimeProvider(Now), TestContext.CancellationToken);
        if (plan is not null)
        {
            context = context with { Faults = plan, Events = new RecordingSurlEventPublisher() };
        }

        if (events is not null)
        {
            context = context with { Events = events };
        }

        return new HttpRequestAnswerer(
            context, contentStore, (policy ?? new AnonymousAuthenticationPolicy()).StartHttpConnection(null), scriptedResponses: routes, privacyPassIssuer: endpoint);
    }

    private static string AnswerText(HttpAnswer answer) => Encoding.UTF8.GetString(((HttpAnswerBody.Bytes)answer.Body).Content.Span);

    private static string PassFieldOf(HttpAnswer answer, string name) => answer.Fields.Single(field => field.Key == name).Value;

    private async Task<HttpAnswer> DirectoryAnswerAsync(HttpRequest request, PrivacyPassIssuerEndpoint endpoint, ScriptedFaultPlan? plan = null, IAuthenticationPolicy? policy = null)
    {
        var answerer = PrivacyPassAnswerer(endpoint, plan, policy);

        return await new PrivacyPassDirectoryHandler(answerer, answerer, endpoint).AnswerAsync(request, TestContext.CancellationToken);
    }

    [TestMethod]
    public async Task AnswerAsync_IssuerDirectory_ListsTheRequestPathAndTheTokenKeyAsTypeTwo()
    {
        var endpoint = PrivacyPassTestKeys.Endpoint();

        var answer = await DirectoryAnswerAsync(Request("GET", "/.well-known/private-token-issuer-directory"), endpoint);

        Assert.AreEqual(HttpStatus.Ok, answer.Status);
        Assert.IsFalse(answer.IsRefusal);
        Assert.AreEqual("application/private-token-issuer-directory", PassFieldOf(answer, "Content-Type"));
        Assert.AreEqual("max-age=86400", PassFieldOf(answer, "Cache-Control"));
        Assert.AreEqual(((HttpAnswerBody.Bytes)answer.Body).Content.Length.ToString(System.Globalization.CultureInfo.InvariantCulture), PassFieldOf(answer, "Content-Length"));
        Assert.IsTrue(IssuerDirectory.TryRead(((HttpAnswerBody.Bytes)answer.Body).Content.Span, out var directory));
        Assert.AreEqual("/privacy-pass/token-request", directory!.IssuerRequestUri);
        var key = Assert.ContainsSingle(directory.TokenKeys);
        Assert.AreEqual(2, key.TokenType);
        CollectionAssert.AreEqual(endpoint.Issuer!.TokenKey.Encode(), key.TokenKey);
        Assert.IsNull(key.NotBefore);
    }

    [TestMethod]
    public async Task AnswerAsync_IssuerDirectoryHead_HasTheHeadOfAGetAndNoBody()
    {
        var endpoint = PrivacyPassTestKeys.Endpoint();
        var get = await DirectoryAnswerAsync(Request("GET", "/.well-known/private-token-issuer-directory"), endpoint);

        var head = await DirectoryAnswerAsync(Request("HEAD", "/.well-known/private-token-issuer-directory?x=1"), endpoint);

        Assert.AreEqual(HttpStatus.Ok, head.Status);
        Assert.AreEqual(HttpAnswerBody.None, head.Body);
        Assert.AreEqual(PassFieldOf(get, "Content-Length"), PassFieldOf(head, "Content-Length"));
    }

    [TestMethod]
    public async Task AnswerAsync_IssuerDirectoryPost_Is405WithAllowGetHeadAndFixedText()
    {
        var answer = await DirectoryAnswerAsync(Request("POST", "/.well-known/private-token-issuer-directory"), PrivacyPassTestKeys.Endpoint());

        Assert.AreEqual(HttpStatus.MethodNotAllowed, answer.Status);
        Assert.IsTrue(answer.IsRefusal);
        Assert.AreEqual("GET, HEAD", PassFieldOf(answer, "Allow"));
        Assert.AreEqual("405 Method Not Allowed\n", AnswerText(answer));
    }

    [TestMethod]
    public async Task AnswerAsync_IssuerDirectoryUnderALogin_IsAnonymous()
    {
        var policy = new UnitTestAuthenticationPolicy(_ => new HttpAuthenticationVerdict(HttpAuthenticationOutcome.Challenge, [BasicChallenge], null));

        var answer = await DirectoryAnswerAsync(Request("GET", "/.well-known/private-token-issuer-directory"), PrivacyPassTestKeys.Endpoint(), policy: policy);

        Assert.AreEqual(HttpStatus.Ok, answer.Status);
    }

    [TestMethod]
    public async Task AnswerAsync_ErrorFaultOnTheDirectoryPath_AnswersInsteadOfTheDirectory()
    {
        var plan = new ScriptedFaultPlan(new FaultRule("f1", FaultKind.Error) { Path = "/.well-known/private-token-issuer-directory", Reply = "503" });

        var answer = await DirectoryAnswerAsync(Request("GET", "/.well-known/private-token-issuer-directory"), PrivacyPassTestKeys.Endpoint(), plan);

        Assert.AreEqual(HttpStatus.ServiceUnavailable, answer.Status);
    }

    [TestMethod]
    public async Task AnswerAsync_OtherPathThroughTheDirectoryHandler_GoesToTheAnswerer()
    {
        var answer = await DirectoryAnswerAsync(Request("POST", "/hello.txt"), PrivacyPassTestKeys.Endpoint());

        Assert.AreEqual(HttpStatus.MethodNotAllowed, answer.Status);
        Assert.AreEqual("GET, HEAD", PassFieldOf(answer, "Allow"));
    }

    [TestMethod]
    public async Task AnswerAsync_TokenRequestBuiltInTheTest_IsAnsweredWithAResponseThatFinalizesToAValidToken()
    {
        var endpoint = PrivacyPassTestKeys.Endpoint();
        Assert.IsTrue(TokenChallengeBuilder.TryBuild("issuer.example", "/hello.txt", "origin.example", out var challenge));
        var requester = new PrivacyPassTokenRequester(new SeededPrivacyPassRandom(7, "client"));
        var pending = requester.BeginIssuance(challenge!, endpoint.Issuer!.TokenKey);

        var answer = await PrivacyPassAnswerer(endpoint).AnswerAsync(PrivacyPassPost(pending.Request.Encode(), accept: "application/private-token-response"), TestContext.CancellationToken);

        Assert.AreEqual(HttpStatus.Ok, answer.Status);
        Assert.IsFalse(answer.IsRefusal);
        Assert.AreEqual("application/private-token-response", PassFieldOf(answer, "Content-Type"));
        Assert.AreEqual("256", PassFieldOf(answer, "Content-Length"));
        Assert.AreEqual("no-store", PassFieldOf(answer, "Cache-Control"));
        Assert.IsTrue(requester.TryFinishIssuance(pending, ((HttpAnswerBody.Bytes)answer.Body).Content.Span, out var token));
        Assert.AreEqual(TokenCheckResult.Accepted, new PrivacyPassTokenChecker([endpoint.Issuer!.TokenKey]).Check(token!.Encode(), challenge!));
    }

    [TestMethod]
    [DataRow("*/*")]
    [DataRow("application/*")]
    [DataRow("text/plain, Application/Private-Token-Response;q=0.5")]
    public async Task AnswerAsync_AnAcceptFieldThatAdmitsTheResponse_IsAnswered200(string accept)
    {
        var endpoint = PrivacyPassTestKeys.Endpoint();

        var answer = await PrivacyPassAnswerer(endpoint).AnswerAsync(PrivacyPassPost(PrivacyPassRequestBytes(endpoint.Issuer!.TokenKey), accept: accept), TestContext.CancellationToken);

        Assert.AreEqual(HttpStatus.Ok, answer.Status);
    }

    [TestMethod]
    public async Task AnswerAsync_AnAcceptFieldThatDoesNotAdmitTheResponse_Is415()
    {
        var endpoint = PrivacyPassTestKeys.Endpoint();

        var answer = await PrivacyPassAnswerer(endpoint).AnswerAsync(PrivacyPassPost(PrivacyPassRequestBytes(endpoint.Issuer!.TokenKey), accept: "application/json"), TestContext.CancellationToken);

        Assert.AreEqual(415, answer.Status.Code);
        Assert.IsTrue(answer.IsRefusal);
        Assert.AreEqual("415 Unsupported Media Type\n", AnswerText(answer));
    }

    [TestMethod]
    [DataRow("application/json")]
    [DataRow("")]
    public async Task AnswerAsync_AWrongOrMissingContentType_Is415WithAFixedTextAndNoEcho(string contentType)
    {
        var endpoint = PrivacyPassTestKeys.Endpoint();

        var answer = await PrivacyPassAnswerer(endpoint).AnswerAsync(PrivacyPassPost(PrivacyPassRequestBytes(endpoint.Issuer!.TokenKey), contentType), TestContext.CancellationToken);

        Assert.AreEqual(415, answer.Status.Code);
        Assert.AreEqual("415 Unsupported Media Type\n", AnswerText(answer));
    }

    [TestMethod]
    public async Task AnswerAsync_ARequestOfAnotherTokenType_Is422()
    {
        var endpoint = PrivacyPassTestKeys.Endpoint();
        var bytes = PrivacyPassRequestBytes(endpoint.Issuer!.TokenKey);
        bytes[1] = 1;

        var answer = await PrivacyPassAnswerer(endpoint).AnswerAsync(PrivacyPassPost(bytes), TestContext.CancellationToken);

        Assert.AreEqual(422, answer.Status.Code);
        Assert.IsFalse(answer.IsRefusal);
        Assert.AreEqual("422 Unprocessable Content\n", AnswerText(answer));
    }

    [TestMethod]
    public async Task AnswerAsync_ARequestForAnUnknownKeyId_Is422()
    {
        var endpoint = PrivacyPassTestKeys.Endpoint();
        var bytes = PrivacyPassRequestBytes(endpoint.Issuer!.TokenKey);
        bytes[2] ^= 0xFF;

        var answer = await PrivacyPassAnswerer(endpoint).AnswerAsync(PrivacyPassPost(bytes), TestContext.CancellationToken);

        Assert.AreEqual(422, answer.Status.Code);
    }

    [TestMethod]
    public async Task AnswerAsync_ARequestOfTheWrongSizeOrAnOutOfRangeBlindedMessage_Is422()
    {
        var endpoint = PrivacyPassTestKeys.Endpoint();
        var good = PrivacyPassRequestBytes(endpoint.Issuer!.TokenKey);
        var outOfRange = (byte[])good.Clone();
        Array.Fill(outOfRange, (byte)0xFF, 3, outOfRange.Length - 3);
        var answerer = PrivacyPassAnswerer(endpoint);

        var truncated = await answerer.AnswerAsync(PrivacyPassPost(good[..258]), TestContext.CancellationToken);
        var empty = await answerer.AnswerAsync(PrivacyPassPost([]), TestContext.CancellationToken);
        var range = await answerer.AnswerAsync(PrivacyPassPost(outOfRange), TestContext.CancellationToken);

        Assert.AreEqual(422, truncated.Status.Code);
        Assert.AreEqual(422, empty.Status.Code);
        Assert.AreEqual(422, range.Status.Code);
    }

    [TestMethod]
    public async Task AnswerAsync_ARequestWithNoBodyAnnounced_IsReadAsEmptyAndIs422()
    {
        var request = new HttpRequest("POST", "/privacy-pass/token-request", "example.test", [new("Content-Type", TokenRequestType)], new UnitTestRequestBody(isReadable: true, isAnnounced: false));

        var answer = await PrivacyPassAnswerer(PrivacyPassTestKeys.Endpoint()).AnswerAsync(request, TestContext.CancellationToken);

        Assert.AreEqual(422, answer.Status.Code);
    }

    [TestMethod]
    public async Task AnswerAsync_ABodyOverOneKibibyteAnnounced_Is413AndRefused()
    {
        var answer = await PrivacyPassAnswerer(PrivacyPassTestKeys.Endpoint()).AnswerAsync(PrivacyPassPost(new byte[1025]), TestContext.CancellationToken);

        Assert.AreEqual(HttpStatus.ContentTooLarge, answer.Status);
        Assert.IsTrue(answer.IsRefusal);
        Assert.AreEqual("413 Content Too Large\n", AnswerText(answer));
    }

    [TestMethod]
    public async Task AnswerAsync_AChunkedBodyOverOneKibibyte_Is413AndRefused()
    {
        var request = new HttpRequest("POST", "/privacy-pass/token-request", "example.test", [new("Content-Type", TokenRequestType)], new UnannouncedLengthBody(new byte[1025]));

        var answer = await PrivacyPassAnswerer(PrivacyPassTestKeys.Endpoint()).AnswerAsync(request, TestContext.CancellationToken);

        Assert.AreEqual(HttpStatus.ContentTooLarge, answer.Status);
        Assert.IsTrue(answer.IsRefusal);
    }

    [TestMethod]
    public async Task AnswerAsync_ABodyThatEndsEarly_IsRefusedAsAnyBodyIs()
    {
        var request = new HttpRequest("POST", "/privacy-pass/token-request", "example.test", [new("Content-Type", TokenRequestType)], new CopyingRequestBody([], outcome: HttpRequestBodyDiscardOutcome.TooLarge));

        var answer = await PrivacyPassAnswerer(PrivacyPassTestKeys.Endpoint()).AnswerAsync(request, TestContext.CancellationToken);

        Assert.AreEqual(413, answer.Status.Code);
        Assert.IsTrue(answer.IsRefusal);
    }

    [TestMethod]
    public async Task AnswerAsync_ARequestWhoseBodyFramingIsNotRead_Is400AndRefused()
    {
        var request = new HttpRequest("POST", "/privacy-pass/token-request", "example.test", [new("Content-Type", TokenRequestType)], new UnitTestRequestBody(isReadable: false));

        var answer = await PrivacyPassAnswerer(PrivacyPassTestKeys.Endpoint()).AnswerAsync(request, TestContext.CancellationToken);

        Assert.AreEqual(HttpStatus.BadRequest, answer.Status);
        Assert.IsTrue(answer.IsRefusal);
    }

    [TestMethod]
    public async Task AnswerAsync_OtherMethodOnTheRequestPath_Is405WithAllowPost()
    {
        var answer = await PrivacyPassAnswerer(PrivacyPassTestKeys.Endpoint()).AnswerAsync(Request("GET", "/privacy-pass/token-request"), TestContext.CancellationToken);

        Assert.AreEqual(HttpStatus.MethodNotAllowed, answer.Status);
        Assert.IsTrue(answer.IsRefusal);
        Assert.AreEqual("POST", PassFieldOf(answer, "Allow"));
        Assert.AreEqual("405 Method Not Allowed\n", AnswerText(answer));
    }

    [TestMethod]
    public async Task AnswerAsync_ABlindSignatureThatFailsTheRsaCheck_Is500WithTheFixedTextIssuanceFailed()
    {
        var endpoint = new PrivacyPassIssuerEndpoint(new TokenIssuer(PrivacyPassTestKeys.Broken));
        var log = new RecordingExchangeLog();
        var request = PrivacyPassPost(PrivacyPassRequestBytes(endpoint.Issuer!.TokenKey));

        var answer = await PrivacyPassAnswerer(endpoint, log: log).AnswerAsync(request, TestContext.CancellationToken);

        Assert.AreEqual(500, answer.Status.Code);
        Assert.AreEqual("issuance failed", AnswerText(answer));
        Assert.AreEqual("text/plain; charset=utf-8", PassFieldOf(answer, "Content-Type"));
    }

    [TestMethod]
    public async Task AnswerAsync_ALoginThatRefusesTheRequestPath_Is401AndNothingIsIssued()
    {
        var endpoint = PrivacyPassTestKeys.Endpoint();
        var policy = new UnitTestAuthenticationPolicy(_ => new HttpAuthenticationVerdict(HttpAuthenticationOutcome.Challenge, [BasicChallenge], null));

        var answer = await PrivacyPassAnswerer(endpoint, policy: policy).AnswerAsync(PrivacyPassPost(PrivacyPassRequestBytes(endpoint.Issuer!.TokenKey)), TestContext.CancellationToken);

        Assert.AreEqual(HttpStatus.Unauthorized, answer.Status);
    }

    [TestMethod]
    public async Task AnswerAsync_AnErrorFaultOnTheRequestPath_AnswersInsteadOfTheIssuer()
    {
        var endpoint = PrivacyPassTestKeys.Endpoint();
        var plan = new ScriptedFaultPlan(new FaultRule("f1", FaultKind.Error) { Path = "/privacy-pass/token-request", Reply = "503" });

        var answer = await PrivacyPassAnswerer(endpoint, plan).AnswerAsync(PrivacyPassPost(PrivacyPassRequestBytes(endpoint.Issuer!.TokenKey)), TestContext.CancellationToken);

        Assert.AreEqual(HttpStatus.ServiceUnavailable, answer.Status);
    }

    [TestMethod]
    public async Task AnswerAsync_ARouteForTheRequestPath_AnswersInsteadOfTheIssuer()
    {
        var endpoint = PrivacyPassTestKeys.Endpoint();
        var routes = new ScriptedHttpResponses();
        routes.Add("POST", "/privacy-pass/token-request", 503, "", null, "Retry-After: 1", null, false);

        var answer = await PrivacyPassAnswerer(endpoint, routes: routes).AnswerAsync(PrivacyPassPost(PrivacyPassRequestBytes(endpoint.Issuer!.TokenKey)), TestContext.CancellationToken);

        Assert.AreEqual(503, answer.Status.Code);
    }

    [TestMethod]
    public async Task AnswerAsync_AChosenRequestPath_IsTheOneIssued()
    {
        var endpoint = PrivacyPassTestKeys.Endpoint("/issue");
        var answerer = PrivacyPassAnswerer(endpoint);

        var chosen = await answerer.AnswerAsync(PrivacyPassPost(PrivacyPassRequestBytes(endpoint.Issuer!.TokenKey), target: "/issue?x=1"), TestContext.CancellationToken);
        var other = await answerer.AnswerAsync(PrivacyPassPost(PrivacyPassRequestBytes(endpoint.Issuer!.TokenKey)), TestContext.CancellationToken);

        Assert.AreEqual(HttpStatus.Ok, chosen.Status);
        Assert.AreEqual(HttpStatus.MethodNotAllowed, other.Status);
        Assert.AreEqual("GET, HEAD", PassFieldOf(other, "Allow"));
    }

    [TestMethod]
    public async Task AnswerAsync_WithoutTheOptIn_TheIssuerPathsAreServedAsBefore()
    {
        var answerer = PrivacyPassAnswerer(null);

        var post = await answerer.AnswerAsync(PrivacyPassPost(new byte[259]), TestContext.CancellationToken);
        var directory = await answerer.AnswerAsync(Request("GET", "/.well-known/private-token-issuer-directory"), TestContext.CancellationToken);

        Assert.AreEqual(HttpStatus.MethodNotAllowed, post.Status);
        Assert.AreEqual("GET, HEAD", PassFieldOf(post, "Allow"));
        Assert.AreEqual(HttpStatus.NotFound, directory.Status);
    }

    // A body whose length is not announced (chunked), as the issuer reads it through a cap.
    private sealed class UnannouncedLengthBody(byte[] content) : IHttpRequestBody
    {
        public bool IsAnnounced => true;

        public long? AnnouncedLength => null;

        public bool IsReadable => true;

        public Task<HttpRequestBodyDiscardOutcome> DiscardAsync(IncrementalHash? bodyHash, CancellationToken cancellationToken) =>
            Task.FromResult(HttpRequestBodyDiscardOutcome.Discarded);

        public async Task<HttpRequestBodyDiscardOutcome> CopyToAsync(Stream destination, CancellationToken cancellationToken)
        {
            await destination.WriteAsync(content, cancellationToken);

            return HttpRequestBodyDiscardOutcome.Discarded;
        }
    }
}
