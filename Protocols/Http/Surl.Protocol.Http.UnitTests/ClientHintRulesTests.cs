using Surl.HttpServing;
using Surl.Protocol.Abstractions;

namespace Surl.Protocol.Http;

/// <summary>The advertisements, the <c>--vary</c> rules and the handler that writes <c>Accept-CH</c>, <c>Critical-CH</c> and <c>Vary</c> (ADR-0226).</summary>
[TestClass]
public sealed class ClientHintRulesTests
{
    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public void AcceptHintsFor_SeveralMatchingItems_MergesWithoutDuplicatesKeepingTheFirstSpelling()
    {
        var rules = new ClientHintHeaderRules(
            [
                new("*", ["Sec-CH-UA", "Sec-CH-UA-Mobile"]),
                new("/a/*", ["sec-ch-ua", "Sec-CH-UA-Platform"]),
                new("/b/*", ["Save-Data"]),
            ],
            [new("/a/*", ["Sec-CH-UA-Platform"])]);

        CollectionAssert.AreEqual(new[] { "Sec-CH-UA", "Sec-CH-UA-Mobile", "Sec-CH-UA-Platform" }, rules.AcceptHintsFor("/a/x").ToArray());
        CollectionAssert.AreEqual(new[] { "Sec-CH-UA-Platform" }, rules.CriticalHintsFor("/a/x").ToArray());
        Assert.IsEmpty(rules.CriticalHintsFor("/b/x").ToArray());
    }

    [TestMethod]
    public void Constructors_NullLists_Throw()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => new ClientHintHeaderRules(null!, []));
        Assert.ThrowsExactly<ArgumentNullException>(() => new ClientHintHeaderRules([], null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => new ClientHintVariantRules(null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => new ClientHintVariantRules([]).Choose("/", null!));
    }

    [TestMethod]
    public void Choose_SeveralFieldLines_AreJoinedAndMatchedAsAWhole()
    {
        var rules = new ClientHintVariantRules([new("*", "Sec-CH-UA", "*\"Firefox\"*", "/ff.html")]);

        var choice = rules.Choose("/", [new("sec-ch-ua", "\"Not A;Brand\";v=\"99\""), new("Sec-CH-UA", " \"Firefox\";v=\"130\" ")]);

        Assert.AreEqual(new ClientHintChoice(1, "Sec-CH-UA", "\"Not A;Brand\";v=\"99\", \"Firefox\";v=\"130\"", "/ff.html"), choice);
    }

    [TestMethod]
    public void Choose_FieldAbsentOrValueDiffers_IsNone()
    {
        var rules = new ClientHintVariantRules([new("*", "X-A", "*", "/a")]);

        Assert.AreSame(ClientHintChoice.None, rules.Choose("/", []));
        Assert.AreSame(ClientHintChoice.None, new ClientHintVariantRules([new("*", "X-A", "b", "/a")]).Choose("/", [new("X-A", "c")]));
        Assert.AreSame(ClientHintChoice.None, new ClientHintVariantRules([new("/x", "X-A", "*", "/a")]).Choose("/y", [new("X-A", "c")]));
    }

    [TestMethod]
    public void FieldsFor_RulesOfThePath_ListsEachFieldOnceInOrder()
    {
        var rules = new ClientHintVariantRules([new("*", "B", "1", "/1"), new("/x", "A", "1", "/2"), new("*", "b", "2", "/3"), new("/y", "C", "1", "/4")]);

        CollectionAssert.AreEqual(new[] { "B", "A" }, rules.FieldsFor("/x").ToArray());
        Assert.IsTrue(rules.AnyMatches("/y"));
        Assert.IsFalse(new ClientHintVariantRules([new("/z", "A", "1", "/1")]).AnyMatches("/x"));
    }

    [TestMethod]
    public async Task AnswerAsync_AdvertisedPath_CarriesAcceptCHAndCriticalCHByteForByte()
    {
        var handler = Handler(200, [], new ClientHintHeaderRules([new("*", ["Sec-CH-UA-Mobile", "Sec-CH-UA"]), new("/a", ["Save-Data"])], [new("/a", ["Sec-CH-UA-Mobile"])]), []);

        var answer = await handler.AnswerAsync(Request("GET", "/a?x=1"), TestContext.CancellationToken);

        CollectionAssert.AreEqual(
            new KeyValuePair<string, string>[] { new("Server", "surl"), new("Accept-CH", "Sec-CH-UA-Mobile, Sec-CH-UA, Save-Data"), new("Critical-CH", "Sec-CH-UA-Mobile"), new("Vary", "Sec-CH-UA-Mobile") },
            answer.Fields.ToArray());
    }

    [TestMethod]
    [DataRow(200, "GET", true)]
    [DataRow(206, "HEAD", true)]
    [DataRow(304, "GET", true)]
    [DataRow(404, "GET", false)]
    [DataRow(200, "POST", false)]
    public async Task AnswerAsync_VaryOnlyOnSuccessfulGetAndHead(int status, string method, bool varies)
    {
        var handler = Handler(status, [], null, [new("*", "Sec-CH-UA-Mobile", "?1", "/m")]);

        var answer = await handler.AnswerAsync(Request(method, "/"), TestContext.CancellationToken);

        Assert.AreEqual(varies, answer.Fields.Any(field => field.Key == "Vary"));
        Assert.IsFalse(answer.Fields.Any(field => field.Key is "Accept-CH" or "Critical-CH"));
    }

    [TestMethod]
    public async Task AnswerAsync_ExistingVary_IsMergedIntoAndStarIsLeftAlone()
    {
        var variants = new ClientHintVariantRule[] { new("*", "Sec-CH-UA-Mobile", "?1", "/m"), new("*", "Accept-Language", "de", "/de") };
        var merged = await Handler(200, [new("Vary", "accept-language, Origin")], null, variants).AnswerAsync(Request("GET", "/"), TestContext.CancellationToken);
        var star = await Handler(200, [new("Vary", "*")], null, variants).AnswerAsync(Request("GET", "/"), TestContext.CancellationToken);
        var complete = await Handler(200, [new("Vary", "Accept-Language, Sec-CH-UA-Mobile")], null, variants).AnswerAsync(Request("GET", "/"), TestContext.CancellationToken);

        Assert.AreEqual("accept-language, Origin, Sec-CH-UA-Mobile", merged.Fields.Single(field => field.Key == "Vary").Value);
        Assert.AreEqual("*", star.Fields.Single(field => field.Key == "Vary").Value);
        Assert.AreEqual("Accept-Language, Sec-CH-UA-Mobile", complete.Fields.Single(field => field.Key == "Vary").Value);
    }

    [TestMethod]
    public async Task AnswerAsync_CriticalHintWithoutRule_IsNamedInVary()
    {
        var handler = Handler(200, [], new ClientHintHeaderRules([], [new("*", ["Sec-CH-UA-Mobile"])]), []);

        var answer = await handler.AnswerAsync(Request("GET", "/"), TestContext.CancellationToken);

        Assert.AreEqual("Sec-CH-UA-Mobile", answer.Fields.Single(field => field.Key == "Vary").Value);
    }

    [TestMethod]
    public async Task AnswerAsync_NothingMatches_FieldsAreUnchanged()
    {
        var handler = Handler(200, [], new ClientHintHeaderRules([new("/x", ["Save-Data"])], []), [new("/x", "A", "1", "/1")]);

        var answer = await handler.AnswerAsync(Request("GET", "/y"), TestContext.CancellationToken);

        CollectionAssert.AreEqual(new KeyValuePair<string, string>[] { new("Server", "surl") }, answer.Fields.ToArray());
    }

    [TestMethod]
    public void Wrap_NoRules_ReturnsTheHandlerItself()
    {
        var inner = new FixedHandler(200, []);

        Assert.AreSame(inner, ClientHintHandler.Wrap(inner, null, null));
        Assert.AreNotSame(inner, ClientHintHandler.Wrap(inner, new ClientHintHeaderRules([], []), null));
        Assert.AreNotSame(inner, ClientHintHandler.Wrap(inner, null, new ClientHintVariantRules([])));
    }

    private static IHttpRequestHandler Handler(int status, KeyValuePair<string, string>[] fields, ClientHintHeaderRules? headers, ClientHintVariantRule[] variants) =>
        ClientHintHandler.Wrap(new FixedHandler(status, fields), headers, new ClientHintVariantRules(variants));

    private static HttpRequest Request(string method, string target) => new(method, target, "127.0.0.1", [], new UnreadRequestBody());

    private sealed class FixedHandler(int status, KeyValuePair<string, string>[] fields) : IHttpRequestHandler
    {
        public Task<HttpAnswer> AnswerAsync(HttpRequest request, CancellationToken cancellationToken) =>
            Task.FromResult(new HttpAnswer(new Surl.HttpMessage.HttpStatus(status, "x"), [new("Server", "surl"), .. fields], HttpAnswerBody.None, false, false));
    }

    private sealed class UnreadRequestBody : IHttpRequestBody
    {
        public bool IsAnnounced => false;

        public long? AnnouncedLength => null;

        public bool IsReadable => false;

        public Task<HttpRequestBodyDiscardOutcome> DiscardAsync(System.Security.Cryptography.IncrementalHash? bodyHash, CancellationToken cancellationToken) =>
            throw new AssertFailedException("The handler read the body.");

        public Task<HttpRequestBodyDiscardOutcome> CopyToAsync(Stream destination, CancellationToken cancellationToken) =>
            throw new AssertFailedException("The handler read the body.");
    }
}
