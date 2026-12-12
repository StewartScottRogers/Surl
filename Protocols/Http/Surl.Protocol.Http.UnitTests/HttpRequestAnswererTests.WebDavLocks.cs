using System.Text;
using Surl.Content;
using Surl.HttpMessage;
using Surl.HttpServing;
using Surl.Protocol.Abstractions;
using Surl.WebDav;
using static Surl.Protocol.Http.HttpServerHarness;

namespace Surl.Protocol.Http;

/// <summary>
/// A <c>PUT</c> under <c>--allow-uploads</c> and <c>--webdav</c> honours the WebDAV locks given to the server (RFC 4918 sections 7.4,
/// 7.5, 10.4 and 11.3; ADR-0213 decision 7; BL-2855): without the lock token in <c>If</c> it is <c>423</c>, and the file stands.
/// </summary>
public sealed partial class HttpRequestAnswererTests
{
    private const string LockedFileName = "up.bin";

    private static readonly byte[] OriginalLockedBytes = Encoding.ASCII.GetBytes("original");

    private (HttpRequestAnswerer Answerer, InMemoryContentFileSystem FileSystem, WebDavState State, RecordingSurlEventPublisher Events) LockedUploadServer(
        bool webDavOn = true, bool stateOn = true, IAuthenticationPolicy? policy = null)
    {
        var events = new RecordingSurlEventPublisher();
        var fileSystem = new InMemoryContentFileSystem(new FixedTimeProvider(Now));
        WriteStored(fileSystem, LockedFileName, "original");
        fileSystem.CreateDirectory(Path.Join(UploadRoot, "docs"));
        var store = new ContentStore(UploadRoot, fileSystem, new ContentExposureOptions { AllowUploads = true }, [], [], events, new ScriptedFaultPlan());
        var state = new WebDavState(new FixedTimeProvider(Now));
        var answerer = new HttpRequestAnswerer(
            Context(new RecordingExchangeLog(), new FixedTimeProvider(Now), TestContext.CancellationToken),
            store,
            (policy ?? new AnonymousAuthenticationPolicy()).StartHttpConnection(null),
            webDav: webDavOn ? new PropfindAnswerer(store) : null,
            webDavState: stateOn ? state : null);

        return (answerer, fileSystem, state, events);
    }

    private static string GrantLock(WebDavState state, string key, bool deep)
    {
        state.Locks.TryGrant(key, true, deep, null, null, 600, out var held);

        return held!.Token;
    }

    private async Task<HttpAnswer> PutLockedAsync(HttpRequestAnswerer answerer, string target, string? ifField)
    {
        IReadOnlyList<KeyValuePair<string, string>> fields = ifField is null ? [] : [Field("If", ifField)];
        var request = new HttpRequest("PUT", target, "example.test", fields, new UnitTestCopyingRequestBody(RecordedUpload));

        return await answerer.AnswerAsync(request, TestContext.CancellationToken);
    }

    [TestMethod]
    public async Task AnswerAsync_PutToALockedFileWithoutIf_Is423LockedNamingTheHrefAndStoresNothing()
    {
        var (answerer, fileSystem, state, events) = LockedUploadServer();
        GrantLock(state, "/" + LockedFileName, deep: false);

        var answer = await PutLockedAsync(answerer, "/" + LockedFileName, null);

        Assert.AreEqual(423, answer.Status.Code);
        Assert.AreEqual("Locked", answer.Status.ReasonPhrase);
        Assert.IsFalse(answer.IsRefusal);
        Assert.IsTrue(answer.LeavesRequestBodyUnread);
        var body = Encoding.UTF8.GetString(((HttpAnswerBody.Bytes)answer.Body).Content.Span);
        StringAssert.Contains(body, "lock-token-submitted");
        StringAssert.Contains(body, "<D:href>/" + LockedFileName + "</D:href>");
        CollectionAssert.AreEqual(OriginalLockedBytes, ReadStored(fileSystem, LockedFileName));
        Assert.IsEmpty(events.Events.OfType<StoreChangedEvent>());
    }

    [TestMethod]
    public async Task AnswerAsync_PutToALockedFileWithItsTokenInIf_StoresTheFileAs204()
    {
        var (answerer, fileSystem, state, _) = LockedUploadServer();
        var token = GrantLock(state, "/" + LockedFileName, deep: false);

        var answer = await PutLockedAsync(answerer, "/" + LockedFileName, $"(<{token}>)");

        Assert.AreEqual(204, answer.Status.Code);
        CollectionAssert.AreEqual(RecordedUpload, ReadStored(fileSystem, LockedFileName));
    }

    [TestMethod]
    [DataRow("(<opaquelocktoken:unknown>)", 412)]
    [DataRow("(<", 400)]
    public async Task AnswerAsync_PutToALockedFileWithAnIfThatFailsOrIsMalformed_Is412Or400AndTheFileStands(string ifField, int expected)
    {
        var (answerer, fileSystem, state, _) = LockedUploadServer();
        GrantLock(state, "/" + LockedFileName, deep: false);

        var answer = await PutLockedAsync(answerer, "/" + LockedFileName, ifField);

        Assert.AreEqual(expected, answer.Status.Code);
        CollectionAssert.AreEqual(OriginalLockedBytes, ReadStored(fileSystem, LockedFileName));
    }

    [TestMethod]
    public async Task AnswerAsync_PutOfANewFileIntoAFolderLockedDeep_Is423WithoutTheTokenAnd201With()
    {
        var (answerer, fileSystem, state, _) = LockedUploadServer();
        var token = GrantLock(state, "/docs", deep: true);

        var refused = await PutLockedAsync(answerer, "/docs/new.txt", null);
        Assert.AreEqual(423, refused.Status.Code);
        Assert.AreEqual(ContentEntryKind.None, fileSystem.GetEntryKind(Path.Join(UploadRoot, "docs", "new.txt")));

        var stored = await PutLockedAsync(answerer, "/docs/new.txt", $"(<{token}>)");
        Assert.AreEqual(201, stored.Status.Code);
        Assert.AreEqual(ContentEntryKind.File, fileSystem.GetEntryKind(Path.Join(UploadRoot, "docs", "new.txt")));
    }

    [TestMethod]
    [DataRow(false, true)]
    [DataRow(true, false)]
    public async Task AnswerAsync_PutToALockedFileWithWebDavOrItsStateOff_StoresAsBefore(bool webDavOn, bool stateOn)
    {
        var (answerer, fileSystem, state, _) = LockedUploadServer(webDavOn, stateOn);
        GrantLock(state, "/" + LockedFileName, deep: false);

        var answer = await PutLockedAsync(answerer, "/" + LockedFileName, null);

        Assert.AreEqual(204, answer.Status.Code);
        CollectionAssert.AreEqual(RecordedUpload, ReadStored(fileSystem, LockedFileName));
    }

    [TestMethod]
    public async Task AnswerAsync_PutToAPathTheStoreDoesNotMapWithLocksOn_IsTheForbiddenTheUploadGives()
    {
        var (answerer, _, _, _) = LockedUploadServer();

        var answer = await PutLockedAsync(answerer, "/%2e%2e/escape.txt", null);

        Assert.AreEqual(403, answer.Status.Code);
    }

    [TestMethod]
    public async Task AnswerAsync_PutToALockedFileUnderALoginBoundToTheBody_Is423AndTheBodyCheckIsAbandoned()
    {
        var bodyCheck = new UnitTestRequestBodyCheck(_ => throw new InvalidOperationException("The body is never judged."));
        var policy = new UnitTestAuthenticationPolicy(_ => new HttpAuthenticationVerdict(HttpAuthenticationOutcome.Proceed, [], null, BodyCheck: bodyCheck));
        var (answerer, fileSystem, state, _) = LockedUploadServer(policy: policy);
        GrantLock(state, "/" + LockedFileName, deep: false);

        var answer = await PutLockedAsync(answerer, "/" + LockedFileName, null);

        Assert.AreEqual(423, answer.Status.Code);
        Assert.AreEqual(1, bodyCheck.AbandonCount);
        CollectionAssert.AreEqual(OriginalLockedBytes, ReadStored(fileSystem, LockedFileName));
    }

    [TestMethod]
    public async Task ServeAsync_Http1PutToALockedFileWithTheServersState_Is423Locked()
    {
        var (_, fileSystem, state, _) = LockedUploadServer();
        var store = new ContentStore(UploadRoot, fileSystem, new ContentExposureOptions { AllowUploads = true });
        GrantLock(state, "/" + LockedFileName, deep: false);
        var connection = new InMemoryConnection(RecordedFixture.Whole(Ascii($"PUT /{LockedFileName} HTTP/1.1\r\nHost: example.test\r\nContent-Length: 3\r\n\r\nabc")));

        await new HttpProtocolServer(store, new AnonymousAuthenticationPolicy()) { WebDav = new PropfindAnswerer(store), WebDavState = state }
            .ServeAsync(connection, Context(new RecordingExchangeLog(), new ManualTimeProvider(Now), TestContext.CancellationToken));

        StringAssert.StartsWith(Encoding.ASCII.GetString(connection.WrittenBytes), "HTTP/1.1 423 Locked\r\n");
        CollectionAssert.AreEqual(OriginalLockedBytes, ReadStored(fileSystem, LockedFileName));
    }
}
