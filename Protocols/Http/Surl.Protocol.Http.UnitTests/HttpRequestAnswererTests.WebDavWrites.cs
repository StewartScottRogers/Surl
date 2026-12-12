using Surl.Content;
using Surl.HttpMessage;
using Surl.HttpServing;
using Surl.Protocol.Abstractions;
using Surl.WebDav;
using static Surl.Protocol.Http.HttpServerHarness;

namespace Surl.Protocol.Http;

/// <summary>
/// <c>MKCOL</c> and <c>DELETE</c> under <c>--webdav</c> and <c>--allow-uploads</c> reach <c>Surl.WebDav</c> (RFC 4918 sections 9.3 and 9.6,
/// with the locks of section 7; ADR-0213 decision 5; BL-2821). A success has no body: the <c>201</c> carries <c>Content-Length: 0</c> as a
/// <c>PUT</c>'s does and the <c>204</c> carries no <c>Content-Length</c> (RFC 9110 section 8.6).
/// </summary>
public sealed partial class HttpRequestAnswererTests
{
    private static HttpRequest WebDavWriteRequest(string method, string target, IHttpRequestBody? body = null, params KeyValuePair<string, string>[] fields) =>
        new(method, target, "example.test", fields, body ?? new UnitTestRequestBody(isReadable: true, isAnnounced: false));

    [TestMethod]
    public async Task AnswerAsync_MkcolOfANewFolder_Is201WithContentLengthZeroNoBodyAndPublishesTheChangeOnTheExchange()
    {
        var (answerer, fileSystem, _, events) = LockedUploadServer();

        var answer = await answerer.AnswerAsync(WebDavWriteRequest("MKCOL", "/fresh"), TestContext.CancellationToken);

        Assert.AreEqual(201, answer.Status.Code);
        Assert.AreEqual("Created", answer.Status.ReasonPhrase);
        Assert.IsFalse(answer.IsRefusal);
        Assert.AreSame(HttpAnswerBody.None, answer.Body);
        Assert.AreEqual("0", answer.Fields.Single(field => field.Key == "Content-Length").Value);
        Assert.AreEqual(ContentEntryKind.Directory, fileSystem.GetEntryKind(Path.Join(UploadRoot, "fresh")));
        var change = events.Events.OfType<StoreChangedEvent>().Single();
        Assert.AreEqual("/fresh", change.Name);
        Assert.AreEqual(1L, change.ExchangeId);
    }

    [TestMethod]
    [DataRow("/docs", 405)]
    [DataRow("/up.bin", 405)]
    [DataRow("/missing/child", 409)]
    public async Task AnswerAsync_MkcolWhereTheFolderCannotBeMade_Is405Or409WithTheErrorText(string target, int expected)
    {
        var (answerer, _, _, _) = LockedUploadServer();

        var answer = await answerer.AnswerAsync(WebDavWriteRequest("MKCOL", target), TestContext.CancellationToken);

        Assert.AreEqual(expected, answer.Status.Code);
        Assert.IsFalse(answer.IsRefusal);
        Assert.IsInstanceOfType<HttpAnswerBody.Bytes>(answer.Body);
    }

    [TestMethod]
    public async Task AnswerAsync_MkcolWithABody_Is415AndMakesNoFolder()
    {
        var (answerer, fileSystem, _, _) = LockedUploadServer();

        var answer = await answerer.AnswerAsync(WebDavWriteRequest("MKCOL", "/fresh", new UnitTestCopyingRequestBody("<x/>"u8.ToArray())), TestContext.CancellationToken);

        Assert.AreEqual(415, answer.Status.Code);
        Assert.AreEqual(ContentEntryKind.None, fileSystem.GetEntryKind(Path.Join(UploadRoot, "fresh")));
    }

    [TestMethod]
    public async Task AnswerAsync_MkcolInsideALockedFolder_Is423UnlessIfSubmitsTheToken()
    {
        var (answerer, _, state, _) = LockedUploadServer();
        var token = GrantLock(state, "/docs", deep: true);

        var refused = await answerer.AnswerAsync(WebDavWriteRequest("MKCOL", "/docs/sub"), TestContext.CancellationToken);
        var allowed = await answerer.AnswerAsync(WebDavWriteRequest("MKCOL", "/docs/sub", null, Field("If", $"(<{token}>)")), TestContext.CancellationToken);

        Assert.AreEqual(423, refused.Status.Code);
        Assert.AreEqual(201, allowed.Status.Code);
    }

    [TestMethod]
    public async Task AnswerAsync_DeleteOfAFile_Is204WithNoContentLengthNoBodyAndPublishesTheChange()
    {
        var (answerer, fileSystem, _, events) = LockedUploadServer();

        var answer = await answerer.AnswerAsync(WebDavWriteRequest("DELETE", "/" + LockedFileName, new UnitTestCopyingRequestBody("ignored"u8.ToArray())), TestContext.CancellationToken);

        Assert.AreEqual(204, answer.Status.Code);
        Assert.AreEqual("No Content", answer.Status.ReasonPhrase);
        Assert.AreSame(HttpAnswerBody.None, answer.Body);
        Assert.IsFalse(answer.Fields.Any(field => field.Key == "Content-Length"));
        Assert.AreEqual(ContentEntryKind.None, fileSystem.GetEntryKind(Path.Join(UploadRoot, LockedFileName)));
        Assert.AreEqual(1L, events.Events.OfType<StoreChangedEvent>().Single().ExchangeId);
    }

    [TestMethod]
    public async Task AnswerAsync_DeleteOfAFolder_Is204AndTheFolderIsGone()
    {
        var (answerer, fileSystem, _, _) = LockedUploadServer();

        var answer = await answerer.AnswerAsync(WebDavWriteRequest("DELETE", "/docs"), TestContext.CancellationToken);

        Assert.AreEqual(204, answer.Status.Code);
        Assert.AreEqual(ContentEntryKind.None, fileSystem.GetEntryKind(Path.Join(UploadRoot, "docs")));
    }

    [TestMethod]
    public async Task AnswerAsync_DeleteOfAMissingPath_Is404WithTheErrorText()
    {
        var (answerer, _, _, _) = LockedUploadServer();

        var answer = await answerer.AnswerAsync(WebDavWriteRequest("DELETE", "/nothing"), TestContext.CancellationToken);

        Assert.AreEqual(404, answer.Status.Code);
        Assert.IsInstanceOfType<HttpAnswerBody.Bytes>(answer.Body);
    }

    [TestMethod]
    public async Task AnswerAsync_DeleteOfAFolderWithALockedMember_Is207NamingTheMemberWith423AndRemovesNothing()
    {
        var (answerer, fileSystem, state, _) = LockedUploadServer();
        GrantLock(state, "/docs/inner.txt", deep: false);

        var answer = await answerer.AnswerAsync(WebDavWriteRequest("DELETE", "/docs"), TestContext.CancellationToken);

        Assert.AreEqual(207, answer.Status.Code);
        var body = System.Text.Encoding.UTF8.GetString(((HttpAnswerBody.Bytes)answer.Body).Content.Span);
        StringAssert.Contains(body, "/docs/inner.txt");
        StringAssert.Contains(body, "423");
        Assert.AreEqual(ContentEntryKind.Directory, fileSystem.GetEntryKind(Path.Join(UploadRoot, "docs")));
    }

    [TestMethod]
    public async Task AnswerAsync_DeleteOfALockedFile_Is423AndTheFileStands()
    {
        var (answerer, fileSystem, state, _) = LockedUploadServer();
        GrantLock(state, "/" + LockedFileName, deep: false);

        var answer = await answerer.AnswerAsync(WebDavWriteRequest("DELETE", "/" + LockedFileName), TestContext.CancellationToken);

        Assert.AreEqual(423, answer.Status.Code);
        Assert.AreEqual(ContentEntryKind.File, fileSystem.GetEntryKind(Path.Join(UploadRoot, LockedFileName)));
    }

    [TestMethod]
    [DataRow("MKCOL")]
    [DataRow("DELETE")]
    public async Task AnswerAsync_MkcolOrDeleteWithoutAllowUploads_Is405WithTheReadOnlyAllowAsARefusal(string method)
    {
        var answer = await WebDavAnswerer().AnswerAsync(Request(method, "/file.txt"), TestContext.CancellationToken);

        Assert.AreEqual(405, answer.Status.Code);
        Assert.IsTrue(answer.IsRefusal);
        Assert.AreEqual("OPTIONS, GET, HEAD, PROPFIND", answer.Fields.Single(field => field.Key == "Allow").Value);
    }

    [TestMethod]
    [DataRow("MKCOL")]
    [DataRow("DELETE")]
    public async Task AnswerAsync_MkcolOrDeleteWithoutALogin_Is401AndTouchesNothing(string method)
    {
        var policy = new UnitTestAuthenticationPolicy(_ => new HttpAuthenticationVerdict(HttpAuthenticationOutcome.Challenge, [BasicChallenge], null));
        var (answerer, fileSystem, _, _) = LockedUploadServer(policy: policy);

        var answer = await answerer.AnswerAsync(WebDavWriteRequest(method, "/" + LockedFileName), TestContext.CancellationToken);

        Assert.AreEqual(401, answer.Status.Code);
        Assert.AreEqual(ContentEntryKind.File, fileSystem.GetEntryKind(Path.Join(UploadRoot, LockedFileName)));
    }

    [TestMethod]
    [DataRow("MKCOL")]
    [DataRow("DELETE")]
    public async Task AnswerAsync_MkcolOrDeleteWithABodyItCannotRead_Is400AsARefusal(string method)
    {
        var (answerer, _, _, _) = LockedUploadServer();

        var answer = await answerer.AnswerAsync(WebDavWriteRequest(method, "/fresh", new UnitTestCopyingRequestBody([], isReadable: false)), TestContext.CancellationToken);

        Assert.AreEqual(400, answer.Status.Code);
        Assert.IsTrue(answer.IsRefusal);
    }

    [TestMethod]
    public async Task AnswerAsync_DeleteWhoseBodyEndsEarly_Is400AsARefusal()
    {
        var (answerer, fileSystem, _, _) = LockedUploadServer();

        var answer = await answerer.AnswerAsync(WebDavWriteRequest("DELETE", "/" + LockedFileName, new UnitTestCopyingRequestBody([], HttpRequestBodyDiscardOutcome.Incomplete)), TestContext.CancellationToken);

        Assert.AreEqual(400, answer.Status.Code);
        Assert.IsTrue(answer.IsRefusal);
        Assert.AreEqual(ContentEntryKind.File, fileSystem.GetEntryKind(Path.Join(UploadRoot, LockedFileName)));
    }

    [TestMethod]
    public async Task AnswerAsync_MkcolWithAChallengeInTheVerdict_CarriesItOnThe201()
    {
        var policy = new UnitTestAuthenticationPolicy(_ => new HttpAuthenticationVerdict(HttpAuthenticationOutcome.Proceed, ["Negotiate token"], null));
        var (answerer, _, _, _) = LockedUploadServer(policy: policy);

        var answer = await answerer.AnswerAsync(WebDavWriteRequest("MKCOL", "/fresh"), TestContext.CancellationToken);

        Assert.AreEqual(201, answer.Status.Code);
        Assert.AreEqual("Negotiate token", answer.Fields.Single(field => field.Key == "WWW-Authenticate").Value);
    }

    [TestMethod]
    public async Task AnswerAsync_MkcolWithWebDavLocksOff_StillMakesTheFolder()
    {
        var (answerer, _, _, _) = LockedUploadServer(stateOn: false);

        var answer = await answerer.AnswerAsync(WebDavWriteRequest("MKCOL", "/fresh"), TestContext.CancellationToken);

        Assert.AreEqual(201, answer.Status.Code);
    }
}
