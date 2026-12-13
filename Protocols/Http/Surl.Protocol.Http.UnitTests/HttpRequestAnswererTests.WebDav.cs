using System.Security.Cryptography;
using System.Text;
using Surl.Content;
using Surl.HttpMessage;
using Surl.HttpServing;
using Surl.Protocol.Abstractions;
using Surl.WebDav;
using static Surl.Protocol.Http.HttpServerHarness;

namespace Surl.Protocol.Http;

/// <summary>WebDAV under <c>--webdav</c> (ADR-0213, BL-2652): dispatch after the routes, <c>PROPFIND</c>, <c>OPTIONS</c> and the methods not built yet.</summary>
public sealed partial class HttpRequestAnswererTests
{
    private const string PropfindFiniteDepthBody = "<?xml version=\"1.0\" encoding=\"utf-8\"?><D:error xmlns:D=\"DAV:\"><D:propfind-finite-depth /></D:error>";

    [TestMethod]
    [DataRow("0", "/", 1)]
    [DataRow("1", "/", 2)]
    public async Task AnswerAsync_PropfindWithADepthOfZeroOrOne_Is207MultiStatusWithTheResourcesAsXml(string depth, string path, int hrefs)
    {
        var answer = await WebDavAnswerer().AnswerAsync(Request("PROPFIND", path, depth: depth), TestContext.CancellationToken);

        Assert.AreEqual(207, answer.Status.Code);
        Assert.AreEqual("Multi-Status", answer.Status.ReasonPhrase);
        Assert.IsFalse(answer.IsRefusal);
        Assert.AreEqual("application/xml; charset=utf-8", answer.Fields.Single(field => field.Key == "Content-Type").Value);
        var body = Encoding.UTF8.GetString(((HttpAnswerBody.Bytes)answer.Body).Content.Span);
        Assert.AreEqual(body.Length, int.Parse(answer.Fields.Single(field => field.Key == "Content-Length").Value, System.Globalization.CultureInfo.InvariantCulture));
        Assert.AreEqual(hrefs, body.Split("<D:href>").Length - 1);
        Assert.AreEqual(depth == "1", body.Contains("/file.txt", StringComparison.Ordinal));
    }

    [TestMethod]
    [DataRow("infinity")]
    [DataRow(null)]
    public async Task AnswerAsync_PropfindWithInfiniteOrNoDepth_Is403WithTheFiniteDepthPrecondition(string? depth)
    {
        var answer = await WebDavAnswerer().AnswerAsync(Request("PROPFIND", "/", depth: depth), TestContext.CancellationToken);

        Assert.AreEqual(403, answer.Status.Code);
        Assert.AreEqual("application/xml; charset=utf-8", answer.Fields.Single(field => field.Key == "Content-Type").Value);
        Assert.AreEqual(PropfindFiniteDepthBody, Encoding.UTF8.GetString(((HttpAnswerBody.Bytes)answer.Body).Content.Span));
    }

    [TestMethod]
    public async Task AnswerAsync_PropfindAfterAFileIsAddedToTheContentStore_ListsItAtOnce()
    {
        var fileSystem = WebDavFileSystem();
        var answerer = WebDavAnswerer(fileSystem: fileSystem);
        var before = await answerer.AnswerAsync(Request("PROPFIND", "/", depth: "1"), TestContext.CancellationToken);

        AddWebDavFile(fileSystem, "later.txt");
        var after = await answerer.AnswerAsync(Request("PROPFIND", "/", depth: "1"), TestContext.CancellationToken);

        Assert.DoesNotContain("later.txt", Encoding.UTF8.GetString(((HttpAnswerBody.Bytes)before.Body).Content.Span));
        StringAssert.Contains(Encoding.UTF8.GetString(((HttpAnswerBody.Bytes)after.Body).Content.Span), "/later.txt");
    }

    [TestMethod]
    public async Task AnswerAsync_PropfindWithAPropBody_AnswersOnlyThatProperty()
    {
        var body = new CopyingRequestBody("<propfind xmlns=\"DAV:\"><prop><getcontentlength/></prop></propfind>"u8.ToArray());

        var answer = await WebDavAnswerer().AnswerAsync(Request("PROPFIND", "/file.txt", body, "0"), TestContext.CancellationToken);

        Assert.AreEqual(207, answer.Status.Code);
        var text = Encoding.UTF8.GetString(((HttpAnswerBody.Bytes)answer.Body).Content.Span);
        StringAssert.Contains(text, "getcontentlength");
        Assert.DoesNotContain("getetag", text);
    }

    [TestMethod]
    public async Task AnswerAsync_PropfindOfAMissingPath_Is404WithTheErrorText()
    {
        var answer = await WebDavAnswerer().AnswerAsync(Request("PROPFIND", "/nothing", depth: "0"), TestContext.CancellationToken);

        Assert.AreEqual(404, answer.Status.Code);
        Assert.IsFalse(answer.IsRefusal);
        AssertErrorText(answer, "404 Not Found");
    }

    [TestMethod]
    public async Task AnswerAsync_PropfindWithABodyOverOneMebibyte_Is413()
    {
        var body = new CopyingRequestBody(new byte[(1024 * 1024) + 5]);

        var answer = await WebDavAnswerer().AnswerAsync(Request("PROPFIND", "/", body, "0"), TestContext.CancellationToken);

        Assert.AreEqual(413, answer.Status.Code);
    }

    private static UnitTestAuthenticationPolicy BodyCheckingPolicy(UnitTestRequestBodyCheck bodyCheck) =>
        new(_ => new HttpAuthenticationVerdict(HttpAuthenticationOutcome.Proceed, [], null, BodyCheck: bodyCheck));

    private static UnitTestRequestBodyCheck AcceptingBodyCheck() =>
        new(_ => new HttpAuthenticationVerdict(HttpAuthenticationOutcome.Proceed, [], null));

    [TestMethod]
    public async Task AnswerAsync_PropfindWithAPropBodyUnderABodyCheckingLogin_AnswersOnlyThatPropertyFromTheBodyTheCheckHashed()
    {
        var content = "<propfind xmlns=\"DAV:\"><prop><getcontentlength/></prop></propfind>"u8.ToArray();
        var bodyCheck = AcceptingBodyCheck();

        var answer = await WebDavAnswerer(BodyCheckingPolicy(bodyCheck)).AnswerAsync(Request("PROPFIND", "/file.txt", new CopyingRequestBody(content), "0"), TestContext.CancellationToken);

        Assert.AreEqual(207, answer.Status.Code);
        var text = Encoding.UTF8.GetString(((HttpAnswerBody.Bytes)answer.Body).Content.Span);
        StringAssert.Contains(text, "getcontentlength");
        Assert.DoesNotContain("getetag", text);
        CollectionAssert.AreEqual(SHA256.HashData(content), bodyCheck.JudgedBodySha256s.Single());
    }

    [TestMethod]
    public async Task AnswerAsync_PropfindWithNoBodyUnderABodyCheckingLogin_AnswersAllProperties()
    {
        var bodyCheck = AcceptingBodyCheck();

        var answer = await WebDavAnswerer(BodyCheckingPolicy(bodyCheck)).AnswerAsync(Request("PROPFIND", "/file.txt", "0"), TestContext.CancellationToken);

        Assert.AreEqual(207, answer.Status.Code);
        StringAssert.Contains(Encoding.UTF8.GetString(((HttpAnswerBody.Bytes)answer.Body).Content.Span), "getetag");
        CollectionAssert.AreEqual(SHA256.HashData([]), bodyCheck.JudgedBodySha256s.Single());
    }

    [TestMethod]
    public async Task AnswerAsync_PropfindWithABodyOverOneMebibyteUnderABodyCheckingLogin_Is413AfterTheCheckHashedAllOfIt()
    {
        var content = new byte[(1024 * 1024) + 5];
        var bodyCheck = AcceptingBodyCheck();

        var answer = await WebDavAnswerer(BodyCheckingPolicy(bodyCheck)).AnswerAsync(Request("PROPFIND", "/", new CopyingRequestBody(content), "0"), TestContext.CancellationToken);

        Assert.AreEqual(413, answer.Status.Code);
        CollectionAssert.AreEqual(SHA256.HashData(content), bodyCheck.JudgedBodySha256s.Single());
    }

    [TestMethod]
    public async Task AnswerAsync_PropfindWhoseBodyEndsEarlyUnderABodyCheckingLogin_AbandonsTheBodyCheck()
    {
        var bodyCheck = AcceptingBodyCheck();
        var body = new CopyingRequestBody([1], outcome: HttpRequestBodyDiscardOutcome.Incomplete);

        var answer = await WebDavAnswerer(BodyCheckingPolicy(bodyCheck)).AnswerAsync(Request("PROPFIND", "/", body, "0"), TestContext.CancellationToken);

        Assert.IsTrue(answer.IsRefusal);
        Assert.AreEqual(1, bodyCheck.AbandonCount);
    }

    [TestMethod]
    public async Task AnswerAsync_PostWithABodyUnderABodyCheckingLoginWithWebDavOn_IsDiscardedAndHashed()
    {
        var content = "abc"u8.ToArray();
        var bodyCheck = AcceptingBodyCheck();

        await WebDavAnswerer(BodyCheckingPolicy(bodyCheck)).AnswerAsync(Request("POST", "/file.txt", new CopyingRequestBody(content), null), TestContext.CancellationToken);

        Assert.HasCount(1, bodyCheck.JudgedBodySha256s);
    }

    [TestMethod]
    public async Task AnswerAsync_PropfindWithAFolderOfMoreThanTenThousandMembers_Is507InsufficientStorage()
    {
        var fileSystem = WebDavFileSystem();
        for (var index = 0; index <= PropfindAnswerer.MaxMembers; index++)
        {
            AddWebDavFile(fileSystem, $"m{index}.txt");
        }

        var answer = await WebDavAnswerer(fileSystem: fileSystem).AnswerAsync(Request("PROPFIND", "/", depth: "1"), TestContext.CancellationToken);

        Assert.AreEqual(507, answer.Status.Code);
        Assert.AreEqual("Insufficient Storage", answer.Status.ReasonPhrase);
    }

    [TestMethod]
    public async Task AnswerAsync_PropfindWithABodyItCannotRead_IsRefusedWith400()
    {
        var body = new CopyingRequestBody([], isReadable: false);

        var answer = await WebDavAnswerer().AnswerAsync(Request("PROPFIND", "/", body, "0"), TestContext.CancellationToken);

        Assert.AreEqual(400, answer.Status.Code);
        Assert.IsTrue(answer.IsRefusal);
    }

    [TestMethod]
    public async Task AnswerAsync_PropfindWhoseBodyEndsEarly_IsRefused()
    {
        var body = new CopyingRequestBody([], outcome: HttpRequestBodyDiscardOutcome.Incomplete);

        var answer = await WebDavAnswerer().AnswerAsync(Request("PROPFIND", "/", body, "0"), TestContext.CancellationToken);

        Assert.AreEqual(400, answer.Status.Code);
        Assert.IsTrue(answer.IsRefusal);
    }

    [TestMethod]
    public async Task AnswerAsync_OptionsUnderWebDav_Is200WithDavOneAndTheReadOnlyAllow()
    {
        var answer = await WebDavAnswerer().AnswerAsync(Request("OPTIONS", "/file.txt"), TestContext.CancellationToken);

        Assert.AreEqual(HttpStatus.Ok, answer.Status);
        Assert.AreSame(HttpAnswerBody.None, answer.Body);
        CollectionAssert.AreEqual(
            new KeyValuePair<string, string>[]
            {
                new("Date", Date), new("Server", HttpResponseHead.ServerName), new("Allow", "OPTIONS, GET, HEAD, PROPFIND"),
                new("DAV", "1"), new("Content-Length", "0"),
            },
            answer.Fields.ToArray());
    }

    [TestMethod]
    public async Task AnswerAsync_OptionsUnderWebDavAndAllowUploads_AllowsPutToo()
    {
        var answer = await WebDavAnswerer(uploads: true).AnswerAsync(Request("OPTIONS", "*"), TestContext.CancellationToken);

        Assert.AreEqual("OPTIONS, GET, HEAD, PUT, MKCOL, DELETE, COPY, MOVE, PROPFIND", answer.Fields.Single(field => field.Key == "Allow").Value);
    }

    [TestMethod]
    public async Task AnswerAsync_OptionsWithABodyItCannotRead_IsStillAnswered()
    {
        var answer = await WebDavAnswerer().AnswerAsync(Request("OPTIONS", "/", new UnitTestRequestBody(isReadable: false)), TestContext.CancellationToken);

        Assert.AreEqual(200, answer.Status.Code);
    }

    [TestMethod]
    public async Task AnswerAsync_OptionsWhoseBodyEndsEarly_IsRefused()
    {
        var answer = await WebDavAnswerer().AnswerAsync(Request("OPTIONS", "/", new IncompleteDiscardBody()), TestContext.CancellationToken);

        Assert.AreEqual(400, answer.Status.Code);
        Assert.IsTrue(answer.IsRefusal);
    }

    [TestMethod]
    [DataRow("PROPPATCH")]
    [DataRow("LOCK")]
    [DataRow("UNLOCK")]
    public async Task AnswerAsync_AWebDavLockMethodWithNoLockState_Is501WithNoAllow(string method)
    {
        var answer = await WebDavAnswerer(uploads: true).AnswerAsync(Request(method, "/file.txt"), TestContext.CancellationToken);

        Assert.AreEqual(501, answer.Status.Code);
        Assert.IsFalse(answer.Fields.Any(field => field.Key == "Allow"));
    }

    private const string ExclusiveLockInfo = "<D:lockinfo xmlns:D=\"DAV:\"><D:lockscope><D:exclusive/></D:lockscope><D:locktype><D:write/></D:locktype></D:lockinfo>";

    private const string SetColorUpdate = "<D:propertyupdate xmlns:D=\"DAV:\" xmlns:Z=\"urn:z\"><D:set><D:prop><Z:color>red</Z:color></D:prop></D:set></D:propertyupdate>";

    private Task<HttpAnswer> WebDavWriteAsync(HttpRequestAnswerer answerer, string method, string target, string? body = null, params KeyValuePair<string, string>[] fields) =>
        answerer.AnswerAsync(WebDavWriteRequest(method, target, body is null ? null : new UnitTestCopyingRequestBody(Encoding.UTF8.GetBytes(body)), fields), TestContext.CancellationToken);

    [TestMethod]
    public async Task AnswerAsync_LockThenASecondExclusiveLock_Is200WithLockTokenAndLockdiscoveryThen423()
    {
        var answerer = WebDavAnswerer(uploads: true, state: new WebDavState(new FixedTimeProvider(Now)));

        var first = await WebDavWriteAsync(answerer, "LOCK", "/file.txt", ExclusiveLockInfo, Field("Timeout", "Second-60"));
        var second = await WebDavWriteAsync(answerer, "LOCK", "/file.txt", ExclusiveLockInfo);

        Assert.AreEqual(200, first.Status.Code);
        StringAssert.StartsWith(first.Fields.Single(field => field.Key == "Lock-Token").Value, "<");
        StringAssert.Contains(Encoding.UTF8.GetString(((HttpAnswerBody.Bytes)first.Body).Content.Span), "lockdiscovery");
        Assert.AreEqual(423, second.Status.Code);
        Assert.AreEqual("Locked", second.Status.ReasonPhrase);
    }

    [TestMethod]
    public async Task AnswerAsync_LockOfAPathThatMapsToNothing_Is201CreatedWithTheLockBody()
    {
        var (answerer, fileSystem, _, _) = LockedUploadServer();

        var answer = await WebDavWriteAsync(answerer, "LOCK", "/lockme.txt", ExclusiveLockInfo);

        Assert.AreEqual("Created", answer.Status.ReasonPhrase);
        Assert.AreEqual(201, answer.Status.Code);
        Assert.AreEqual(ContentEntryKind.File, fileSystem.GetEntryKind(Path.Join(UploadRoot, "lockme.txt")));
        Assert.IsTrue(answer.Fields.Any(field => field.Key == "Lock-Token"));
    }

    [TestMethod]
    public async Task AnswerAsync_UnlockWithTheTokenAndWithAWrongToken_Is204WithNoContentLengthThen409()
    {
        var answerer = WebDavAnswerer(uploads: true, state: new WebDavState(new FixedTimeProvider(Now)));
        var locked = await WebDavWriteAsync(answerer, "LOCK", "/file.txt", ExclusiveLockInfo);
        var token = locked.Fields.Single(field => field.Key == "Lock-Token").Value;

        var wrong = await WebDavWriteAsync(answerer, "UNLOCK", "/file.txt", null, Field("Lock-Token", "<urn:uuid:no-such-lock>"));
        var right = await WebDavWriteAsync(answerer, "UNLOCK", "/file.txt", null, Field("Lock-Token", token));

        Assert.AreEqual(409, wrong.Status.Code);
        Assert.AreEqual(204, right.Status.Code);
        Assert.AreSame(HttpAnswerBody.None, right.Body);
        Assert.IsFalse(right.Fields.Any(field => field.Key == "Content-Length"));
    }

    [TestMethod]
    public async Task AnswerAsync_ProppatchSetsAProperty_TheNextPropfindListsIt()
    {
        var answerer = WebDavAnswerer(uploads: true, state: new WebDavState(new FixedTimeProvider(Now)));

        var patched = await WebDavWriteAsync(answerer, "PROPPATCH", "/file.txt", SetColorUpdate);
        var listed = await answerer.AnswerAsync(Request("PROPFIND", "/file.txt", depth: "0"), TestContext.CancellationToken);

        Assert.AreEqual(207, patched.Status.Code);
        StringAssert.Contains(Encoding.UTF8.GetString(((HttpAnswerBody.Bytes)listed.Body).Content.Span), "color");
    }

    [TestMethod]
    [DataRow("PROPPATCH")]
    [DataRow("LOCK")]
    [DataRow("UNLOCK")]
    public async Task AnswerAsync_LockMethodsWithoutAllowUploads_Are405WithTheReadOnlyAllow(string method)
    {
        var answerer = WebDavAnswerer(state: new WebDavState(new FixedTimeProvider(Now)));

        var answer = await WebDavWriteAsync(answerer, method, "/file.txt", ExclusiveLockInfo);
        var options = await answerer.AnswerAsync(Request("OPTIONS", "/file.txt"), TestContext.CancellationToken);

        Assert.AreEqual(405, answer.Status.Code);
        Assert.AreEqual("OPTIONS, GET, HEAD, PROPFIND", answer.Fields.Single(field => field.Key == "Allow").Value);
        Assert.AreEqual("1", options.Fields.Single(field => field.Key == "DAV").Value);
    }

    [TestMethod]
    public async Task AnswerAsync_OptionsWithAllowUploadsAndLocks_ListsTheLockMethodsAndClassTwo()
    {
        var answerer = WebDavAnswerer(uploads: true, state: new WebDavState(new FixedTimeProvider(Now)));

        var answer = await answerer.AnswerAsync(Request("OPTIONS", "*"), TestContext.CancellationToken);

        Assert.AreEqual("OPTIONS, GET, HEAD, PUT, MKCOL, DELETE, COPY, MOVE, PROPFIND, PROPPATCH, LOCK, UNLOCK", answer.Fields.Single(field => field.Key == "Allow").Value);
        Assert.AreEqual("1, 2", answer.Fields.Single(field => field.Key == "DAV").Value);
    }

    [TestMethod]
    public async Task AnswerAsync_OptionsWithAllowUploadsButNoLockState_StaysClassOneWithoutTheLockMethods()
    {
        var answer = await WebDavAnswerer(uploads: true).AnswerAsync(Request("OPTIONS", "*"), TestContext.CancellationToken);

        Assert.AreEqual("1", answer.Fields.Single(field => field.Key == "DAV").Value);
        Assert.DoesNotContain("LOCK", answer.Fields.Single(field => field.Key == "Allow").Value);
    }

    [TestMethod]
    [DataRow("GET")]
    [DataRow("HEAD")]
    public async Task AnswerAsync_GetAndHeadUnderWebDav_AreStillServedFromTheContentStore(string method)
    {
        var answer = await WebDavAnswerer().AnswerAsync(Request(method, "/file.txt"), TestContext.CancellationToken);

        Assert.AreEqual(HttpStatus.Ok, answer.Status);
    }

    [TestMethod]
    public async Task AnswerAsync_PostUnderWebDav_Is405WithTheAllowOptionsAnswers()
    {
        var answer = await WebDavAnswerer().AnswerAsync(Request("POST", "/file.txt"), TestContext.CancellationToken);

        Assert.AreEqual(405, answer.Status.Code);
        Assert.AreEqual("OPTIONS, GET, HEAD, PROPFIND", answer.Fields.Single(field => field.Key == "Allow").Value);
    }

    [TestMethod]
    public async Task AnswerAsync_PutUnderWebDavAndAllowUploads_StillStoresAsWithoutWebDav()
    {
        var body = new UnitTestCopyingRequestBody("abc"u8.ToArray());

        var answer = await WebDavAnswerer(uploads: true).AnswerAsync(Request("PUT", "/new.txt", body), TestContext.CancellationToken);

        Assert.AreEqual(201, answer.Status.Code);
    }

    [TestMethod]
    [DataRow("PROPFIND", 501)]
    [DataRow("PROPPATCH", 501)]
    [DataRow("MKCOL", 501)]
    [DataRow("COPY", 501)]
    [DataRow("MOVE", 501)]
    [DataRow("LOCK", 501)]
    [DataRow("UNLOCK", 501)]
    [DataRow("OPTIONS", 405)]
    [DataRow("DELETE", 405)]
    public async Task AnswerAsync_WebDavMethodsWithWebDavOff_AreAnsweredAsBefore(string method, int status)
    {
        var answer = await Answerer().AnswerAsync(Request(method, "/file.txt"), TestContext.CancellationToken);

        Assert.AreEqual(status, answer.Status.Code);
        Assert.AreEqual(status == 405 ? "GET, HEAD" : null, answer.Fields.SingleOrDefault(field => field.Key == "Allow").Value);
        Assert.IsTrue(answer.IsRefusal);
    }

    [TestMethod]
    [DataRow("GET", false)]
    [DataRow("HEAD", false)]
    [DataRow("OPTIONS", false)]
    [DataRow("PROPFIND", false)]
    [DataRow("PUT", true)]
    [DataRow("DELETE", true)]
    [DataRow("MKCOL", true)]
    [DataRow("COPY", true)]
    [DataRow("MOVE", true)]
    [DataRow("PROPPATCH", true)]
    [DataRow("LOCK", true)]
    [DataRow("UNLOCK", true)]
    [DataRow("POST", true)]
    public async Task AnswerAsync_UnderWebDav_TheLoginRuleJudgesEveryMethodButTheFourReadsAsAWrite(string method, bool isWrite)
    {
        var policy = new UnitTestAuthenticationPolicy(_ => new HttpAuthenticationVerdict(HttpAuthenticationOutcome.Proceed, [], null));

        await WebDavAnswerer(policy).AnswerAsync(Request(method, "/file.txt", depth: "0"), TestContext.CancellationToken);

        Assert.AreEqual(isWrite, Assert.ContainsSingle(policy.JudgedRequests).IsWrite);
    }

    [TestMethod]
    [DataRow("OPTIONS")]
    [DataRow("PROPFIND")]
    public async Task AnswerAsync_WithWebDavOff_OptionsAndPropfindStayWritesToTheLoginRule(string method)
    {
        var policy = new UnitTestAuthenticationPolicy(_ => new HttpAuthenticationVerdict(HttpAuthenticationOutcome.Proceed, [], null));

        await Answerer(policy).AnswerAsync(Request(method, "/file.txt"), TestContext.CancellationToken);

        Assert.IsTrue(Assert.ContainsSingle(policy.JudgedRequests).IsWrite);
    }

    [TestMethod]
    public async Task AnswerAsync_PropfindWithoutALogin_Is401AndNeverReachesWebDav()
    {
        var policy = new UnitTestAuthenticationPolicy(_ => new HttpAuthenticationVerdict(HttpAuthenticationOutcome.Challenge, [BasicChallenge], null));

        var answer = await WebDavAnswerer(policy).AnswerAsync(Request("PROPFIND", "/", depth: "0"), TestContext.CancellationToken);

        Assert.AreEqual(401, answer.Status.Code);
    }

    [TestMethod]
    public async Task AnswerAsync_ARouteForAWebDavMethod_OverridesWebDav()
    {
        var responses = new ScriptedHttpResponses();
        responses.Add("PROPFIND", "/file.txt", 200, "scripted", null, null, null, false);

        var answer = await WebDavAnswerer(responses: responses).AnswerAsync(Request("PROPFIND", "/file.txt", depth: "0"), TestContext.CancellationToken);

        Assert.AreEqual("scripted", Encoding.UTF8.GetString(((HttpAnswerBody.Bytes)answer.Body).Content.Span));
    }

    [TestMethod]
    public async Task AnswerAsync_PropfindWithAChallengeInTheVerdict_CarriesItOnTheAnswer()
    {
        var policy = new UnitTestAuthenticationPolicy(_ => new HttpAuthenticationVerdict(HttpAuthenticationOutcome.Proceed, ["Negotiate token"], null));

        var answer = await WebDavAnswerer(policy).AnswerAsync(Request("PROPFIND", "/", depth: "0"), TestContext.CancellationToken);

        Assert.AreEqual("Negotiate token", answer.Fields.Single(field => field.Key == "WWW-Authenticate").Value);
    }

    private static HttpRequest Request(string method, string target, IHttpRequestBody? body, string? depth) =>
        new(method, target, "example.test", depth is null ? [] : [new("Depth", depth)], body ?? new UnitTestRequestBody(isReadable: true, isAnnounced: false));

    private static HttpRequest Request(string method, string target, string? depth) => Request(method, target, null, depth);

    private static InMemoryContentFileSystem WebDavFileSystem()
    {
        var fileSystem = new InMemoryContentFileSystem(new FixedTimeProvider(Now));
        AddWebDavFile(fileSystem, "file.txt");

        return fileSystem;
    }

    private static void AddWebDavFile(InMemoryContentFileSystem fileSystem, string name)
    {
        using var stream = fileSystem.CreateFileForAsyncWrite(Path.Join(InMemoryContentFileSystem.RootPath, name));
        stream.Write("x"u8);
    }

    // A body whose discard ends early, as a connection that closed part way does.
    private sealed class IncompleteDiscardBody : IHttpRequestBody
    {
        public bool IsAnnounced => true;

        public long? AnnouncedLength => null;

        public bool IsReadable => true;

        public Task<HttpRequestBodyDiscardOutcome> DiscardAsync(IncrementalHash? bodyHash, CancellationToken cancellationToken) =>
            Task.FromResult(HttpRequestBodyDiscardOutcome.Incomplete);

        public Task<HttpRequestBodyDiscardOutcome> CopyToAsync(Stream destination, CancellationToken cancellationToken) =>
            throw new AssertFailedException("The answerer copied an OPTIONS body.");
    }

    private HttpRequestAnswerer WebDavAnswerer(IAuthenticationPolicy? policy = null, bool uploads = false, InMemoryContentFileSystem? fileSystem = null, ScriptedHttpResponses? responses = null, WebDavState? state = null)
    {
        var exposure = ContentExposureOptions.ServeEverythingInsideTheRoot with { AllowUploads = uploads };
        var contentStore = new ContentStore(InMemoryContentFileSystem.RootPath, fileSystem ?? WebDavFileSystem(), exposure);
        var session = (policy ?? new AnonymousAuthenticationPolicy()).StartHttpConnection(null);

        return new HttpRequestAnswerer(
            Context(new RecordingExchangeLog(), new FixedTimeProvider(Now), TestContext.CancellationToken), contentStore, session, scriptedResponses: responses, webDav: new PropfindAnswerer(contentStore, state), webDavState: state);
    }
}
