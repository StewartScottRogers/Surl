using Surl.HttpMessage;
using Surl.HttpServing;

namespace Surl.Protocol.Http;

/// <summary>
/// Which answers <see cref="CompressionDictionaryHandler"/> marks with <c>Use-As-Dictionary</c>: the <c>200</c> to a <c>GET</c> or
/// <c>HEAD</c> of a dictionary's path, and nothing else (RFC 9842 section 2.1; ADR-0214 decision 3).
/// </summary>
[TestClass]
public sealed class CompressionDictionaryHandlerTests
{
    private const string Marked = "match=\"/pages/*\", match-dest=(\"document\"), id=\"v1\"";

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    [DataRow("GET")]
    [DataRow("HEAD")]
    public async Task AnswerAsync_OkOfADictionarysPath_GainsUseAsDictionaryAfterItsOwnFields(string method)
    {
        var inner = new FixedHandler(HttpStatus.Ok);

        var answer = await Handler(inner).AnswerAsync(Request(method, "/dict.bin?v=2"), TestContext.CancellationToken);

        CollectionAssert.AreEqual(
            new KeyValuePair<string, string>[] { new("Server", "surl"), new("Use-As-Dictionary", Marked) },
            answer.Fields.ToArray());
        Assert.AreSame(inner.Answer.Body, answer.Body);
        Assert.AreEqual(HttpStatus.Ok, answer.Status);
    }

    [TestMethod]
    public async Task AnswerAsync_PartialContentAndNotModified_AreNotMarked()
    {
        var partial = await Handler(new FixedHandler(new HttpStatus(206, "Partial Content"))).AnswerAsync(Request("GET", "/dict.bin"), TestContext.CancellationToken);
        var notModified = await Handler(new FixedHandler(new HttpStatus(304, "Not Modified"))).AnswerAsync(Request("GET", "/dict.bin"), TestContext.CancellationToken);
        var missing = await Handler(new FixedHandler(HttpStatus.NotFound)).AnswerAsync(Request("GET", "/dict.bin"), TestContext.CancellationToken);

        Assert.IsFalse(partial.Fields.Any(field => field.Key == "Use-As-Dictionary"));
        Assert.IsFalse(notModified.Fields.Any(field => field.Key == "Use-As-Dictionary"));
        Assert.IsFalse(missing.Fields.Any(field => field.Key == "Use-As-Dictionary"));
    }

    [TestMethod]
    [DataRow("PUT", "/dict.bin")]
    [DataRow("POST", "/dict.bin")]
    [DataRow("GET", "/other.bin")]
    [DataRow("GET", "/dict.bin/")]
    public async Task AnswerAsync_OtherMethodOrPath_IsReturnedAsItIs(string method, string target)
    {
        var inner = new FixedHandler(HttpStatus.Ok);

        var answer = await Handler(inner).AnswerAsync(Request(method, target), TestContext.CancellationToken);

        Assert.AreSame(inner.Answer, answer);
    }

    private static CompressionDictionaryHandler Handler(IHttpRequestHandler inner)
    {
        var store = CompressionDictionaryRulesTests.Store(CompressionDictionaryRulesTests.FileSystem());
        var rule = CompressionDictionaryRuleTests.Rule("/dict.bin", "/pages/*", ["document"], "v1");

        return new CompressionDictionaryHandler(inner, new CompressionDictionaryRules(store, [rule]));
    }

    private static HttpRequest Request(string method, string target) =>
        new(method, target, "127.0.0.1", [], new UnreadRequestBody());

    private sealed class FixedHandler(HttpStatus status) : IHttpRequestHandler
    {
        public HttpAnswer Answer { get; } = new(status, [new("Server", "surl")], HttpAnswerBody.None, false, false);

        public Task<HttpAnswer> AnswerAsync(HttpRequest request, CancellationToken cancellationToken) => Task.FromResult(Answer);
    }

    private sealed class UnreadRequestBody : IHttpRequestBody
    {
        public bool IsAnnounced => false;

        public long? AnnouncedLength => null;

        public bool IsReadable => false;

        public Task<HttpRequestBodyDiscardOutcome> DiscardAsync(System.Security.Cryptography.IncrementalHash? bodyHash, CancellationToken cancellationToken) =>
            throw new AssertFailedException("The handler discarded the request body.");

        public Task<HttpRequestBodyDiscardOutcome> CopyToAsync(Stream destination, CancellationToken cancellationToken) =>
            throw new AssertFailedException("The handler copied the request body.");
    }
}
