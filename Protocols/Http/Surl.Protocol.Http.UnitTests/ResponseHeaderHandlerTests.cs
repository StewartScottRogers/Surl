using Surl.HttpMessage;
using Surl.HttpServing;

namespace Surl.Protocol.Http;

/// <summary>
/// The fields <see cref="ResponseHeaderHandler"/> adds to an answer: which paths match, in what order they are written and
/// what stays as it was (ADR-0209 decisions 2 to 4).
/// </summary>
[TestClass]
public sealed class ResponseHeaderHandlerTests
{
    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    [DataRow("*", "/", true)]
    [DataRow("*", "/any/path.txt", true)]
    [DataRow("/a.txt", "/a.txt", true)]
    [DataRow("/a.txt", "/a.txt?x=1", true)]
    [DataRow("/a.txt", "/a.txt#top", true)]
    [DataRow("/a.txt", "http://127.0.0.1:18050/a.txt?x=1", true)]
    [DataRow("/a.txt", "/A.txt", false)]
    [DataRow("/a.txt", "/a.txt/b", false)]
    [DataRow("/api/*", "/api/v1/orders", true)]
    [DataRow("/api/*", "/api/", true)]
    [DataRow("/api/*", "/api", false)]
    [DataRow("/api/*", "/other/api/x", false)]
    [DataRow("/api/*", "/x?q=/api/y", false)]
    public void MatchesTarget_Pattern_MatchesThePathWithoutItsQuery(string pattern, string target, bool expected)
    {
        var header = new ResponseHeaderDefinition(pattern, "X-A", "1");

        Assert.AreEqual(expected, header.MatchesTarget(target));
    }

    [TestMethod]
    public void MatchesTarget_NullTarget_Throws()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => new ResponseHeaderDefinition("*", "X-A", "1").MatchesTarget(null!));
    }

    [TestMethod]
    public async Task AnswerAsync_MatchingFields_AreAppendedInOrderAndRepeatedNamesStayTwoLines()
    {
        var handler = new ResponseHeaderHandler(
            new FixedHandler(),
            [
                new("*", "Cache-Status", "surl; hit"),
                new("/none", "X-Skipped", "x"),
                new("/api/*", "Priority", "u=1, i"),
                new("*", "Cache-Status", "other; fwd=miss"),
                new("*", "Server", "again"),
            ]);

        var answer = await handler.AnswerAsync(Request("/api/orders?id=1"), TestContext.CancellationToken);

        CollectionAssert.AreEqual(
            new KeyValuePair<string, string>[]
            {
                new("Server", "surl"),
                new("Cache-Status", "surl; hit"),
                new("Priority", "u=1, i"),
                new("Cache-Status", "other; fwd=miss"),
                new("Server", "again"),
            },
            answer.Fields.ToArray());
    }

    [TestMethod]
    public async Task AnswerAsync_ValueIsWrittenAsGiven_EvenWhenNotAStructuredField()
    {
        var handler = new ResponseHeaderHandler(new FixedHandler(), [new("*", "Content-Digest", "not a structured field (")]);

        var answer = await handler.AnswerAsync(Request("/"), TestContext.CancellationToken);

        Assert.AreEqual("not a structured field (", answer.Fields[^1].Value);
    }

    [TestMethod]
    public async Task AnswerAsync_NothingMatches_ReturnsTheSameAnswer()
    {
        var inner = new FixedHandler();
        var handler = new ResponseHeaderHandler(inner, [new("/api/*", "X-A", "1")]);

        var answer = await handler.AnswerAsync(Request("/file.txt"), TestContext.CancellationToken);

        Assert.AreSame(inner.Answer, answer);
    }

    [TestMethod]
    public async Task AnswerAsync_NoFieldsConfigured_ReturnsTheSameAnswer()
    {
        var inner = new FixedHandler();
        var handler = new ResponseHeaderHandler(inner, []);

        var answer = await handler.AnswerAsync(Request("/file.txt"), TestContext.CancellationToken);

        Assert.AreSame(inner.Answer, answer);
    }

    private static HttpRequest Request(string target) =>
        new("GET", target, "127.0.0.1", [], new UnreadRequestBody());

    private sealed class FixedHandler : IHttpRequestHandler
    {
        public HttpAnswer Answer { get; } = new(HttpStatus.Ok, [new("Server", "surl")], HttpAnswerBody.None, false, false);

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
