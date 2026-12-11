using Surl.HttpMessage;
using Surl.HttpServing;
using Surl.Protocol.Abstractions;
using static Surl.Protocol.Http.HttpServerHarness;

namespace Surl.Protocol.Http;

/// <summary>The response header fields ADR-0209 adds to every answer of the HTTP request handler, whatever the answer is.</summary>
public sealed partial class HttpRequestAnswererTests
{
    private static readonly ResponseHeaderDefinition CacheStatus = new("*", "Cache-Status", "surl; hit");

    private static readonly ResponseHeaderDefinition ContentDigest = new("/file.txt", "Content-Digest", "sha-256=:AAAA:");

    [TestMethod]
    public async Task AnswerAsync_ServedFileWithMatchingFields_GetsThemAfterItsOwnInOrder()
    {
        var answerer = WithResponseHeaders(Answerer(), CacheStatus, ContentDigest);

        var answer = await answerer.AnswerAsync(Request("GET", "/file.txt?x=1"), TestContext.CancellationToken);

        Assert.AreEqual(HttpStatus.Ok, answer.Status);
        CollectionAssert.AreEqual(
            FileFields().Append(Field("Cache-Status", "surl; hit")).Append(Field("Content-Digest", "sha-256=:AAAA:")).ToArray(),
            answer.Fields.ToArray());
        Assert.IsInstanceOfType<HttpAnswerBody.ContentFile>(answer.Body);
    }

    [TestMethod]
    public async Task AnswerAsync_ScriptedRouteWithMatchingField_GetsItAfterTheRoutesOwn()
    {
        var responses = new ScriptedHttpResponses();
        responses.Add("GET", "/api/*", 200, "{}", "application/json", "Location: /elsewhere", null, false);
        var answerer = WithResponseHeaders(ScriptedAnswerer(responses), new ResponseHeaderDefinition("/api/*", "RateLimit-Policy", "\"burst\";q=100;w=60"));

        var answer = await answerer.AnswerAsync(Request("GET", "/api/orders/7"), TestContext.CancellationToken);

        CollectionAssert.AreEqual(
            new[] { "Date", "Server", "Location", "Content-Type", "Content-Length", "RateLimit-Policy" },
            answer.Fields.Select(field => field.Key).ToArray());
        Assert.AreEqual("\"burst\";q=100;w=60", answer.Fields[^1].Value);
    }

    [TestMethod]
    public async Task AnswerAsync_NotFound_GetsTheField()
    {
        var answer = await WithResponseHeaders(Answerer(), CacheStatus).AnswerAsync(Request("GET", "/missing"), TestContext.CancellationToken);

        Assert.AreEqual(HttpStatus.NotFound, answer.Status);
        Assert.AreEqual(CacheStatus.Name, answer.Fields[^1].Key);
    }

    [TestMethod]
    public async Task AnswerAsync_MethodNotServed_GetsTheField()
    {
        var answer = await WithResponseHeaders(Answerer(), CacheStatus).AnswerAsync(Request("DELETE", "/file.txt"), TestContext.CancellationToken);

        Assert.AreEqual(405, answer.Status.Code);
        Assert.AreEqual(CacheStatus.Name, answer.Fields[^1].Key);
    }

    [TestMethod]
    public async Task AnswerAsync_Challenge_GetsTheFieldAfterTheChallenge()
    {
        var policy = new UnitTestAuthenticationPolicy(_ => new HttpAuthenticationVerdict(HttpAuthenticationOutcome.Challenge, [BasicChallenge], null));

        var answer = await WithResponseHeaders(Answerer(policy), CacheStatus).AnswerAsync(Request("GET", "/file.txt"), TestContext.CancellationToken);

        Assert.AreEqual(HttpStatus.Unauthorized, answer.Status);
        Assert.AreEqual(new KeyValuePair<string, string>("WWW-Authenticate", BasicChallenge), answer.Fields[^2]);
        Assert.AreEqual(CacheStatus.Name, answer.Fields[^1].Key);
    }

    [TestMethod]
    public async Task AnswerAsync_NotModified_GetsTheField()
    {
        var request = Request("GET", "/file.txt") with { Fields = [Field("If-Modified-Since", "Fri, 01 Jan 2100 00:00:00 GMT")] };

        var answer = await WithResponseHeaders(Answerer(), CacheStatus).AnswerAsync(request, TestContext.CancellationToken);

        Assert.AreEqual(304, answer.Status.Code);
        Assert.AreEqual(CacheStatus.Name, answer.Fields[^1].Key);
    }

    [TestMethod]
    public async Task AnswerAsync_HeadOfAFile_GetsTheFieldAndNoBody()
    {
        var answer = await WithResponseHeaders(Answerer(), ContentDigest).AnswerAsync(Request("HEAD", "/file.txt"), TestContext.CancellationToken);

        Assert.AreSame(HttpAnswerBody.None, answer.Body);
        CollectionAssert.AreEqual(FileFields().Append(Field("Content-Digest", "sha-256=:AAAA:")).ToArray(), answer.Fields.ToArray());
    }

    [TestMethod]
    public async Task AnswerAsync_RequestWhosePathMatchesNoPattern_IsAnsweredAsBefore()
    {
        var plain = await Answerer().AnswerAsync(Request("GET", "/file.txt"), TestContext.CancellationToken);

        var decorated = await WithResponseHeaders(Answerer(), new ResponseHeaderDefinition("/api/*", "X-A", "1"), new ResponseHeaderDefinition("/other", "X-B", "2"))
            .AnswerAsync(Request("GET", "/file.txt"), TestContext.CancellationToken);

        CollectionAssert.AreEqual(plain.Fields.ToArray(), decorated.Fields.ToArray());
        Assert.AreEqual(plain.Status, decorated.Status);
        Assert.AreEqual(plain.Body.GetType(), decorated.Body.GetType());
    }

    private static ResponseHeaderHandler WithResponseHeaders(HttpRequestAnswerer answerer, params ResponseHeaderDefinition[] headers) =>
        new(answerer, headers);
}
