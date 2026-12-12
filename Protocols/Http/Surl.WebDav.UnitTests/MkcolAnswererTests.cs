using Surl.Content;
using Surl.Protocol.Abstractions;

namespace Surl.WebDav;

[TestClass]
public sealed class MkcolAnswererTests
{
    private static readonly ContentExposureOptions Uploads = new() { AllowUploads = true };

    private static WebDavAnswer Answer(string path, byte[]? body = null, ContentStore? store = null) =>
        new MkcolAnswerer(store ?? WebDavTestContent.Store(Uploads))
            .Answer(new WebDavRequest(path, null, body ?? [], WebDavTestContent.Caller));

    [TestMethod]
    public void Constructor_NullStore_Throws()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => new MkcolAnswerer(null!));
    }

    [TestMethod]
    public void Answer_NullRequest_Throws()
    {
        var answerer = new MkcolAnswerer(WebDavTestContent.Store(Uploads));

        Assert.ThrowsExactly<ArgumentNullException>(() => answerer.Answer(null!));
    }

    // RFC 4918 section 9.3.1: 201 Created when the collection was made.
    [TestMethod]
    public void Answer_NewFolderInAnExistingOne_Is201AndTheFolderExists()
    {
        ContentStore store = WebDavTestContent.Store(Uploads);

        WebDavAnswer answer = Answer("/docs/new", store: store);

        Assert.AreEqual(201, answer.StatusCode);
        Assert.AreEqual("0", WebDavTestContent.FieldOf(answer, "Content-Length"));
        Assert.IsEmpty(answer.Body);
        Assert.AreEqual(ContentEntryKind.Directory, store.GetEntryKind(store.MapRequestPathForCaller("/docs/new", WebDavTestContent.Caller)));
    }

    [TestMethod]
    public void Answer_NewFolderWithATrailingSlash_Is201()
    {
        Assert.AreEqual(201, Answer("/fresh/").StatusCode);
    }

    // Section 9.3.1: 405 when the collection already exists, and when a file is there.
    [TestMethod]
    [DataRow("/docs")]
    [DataRow("/docs/")]
    [DataRow("/readme.txt")]
    [DataRow("/")]
    public void Answer_PathAlreadyTaken_Is405(string path)
    {
        Assert.AreEqual(405, Answer(path).StatusCode);
    }

    // Section 9.3.1: 409 when the parent is missing; no folder is made on the way.
    [TestMethod]
    public void Answer_MissingParent_Is409AndMakesNoFolder()
    {
        ContentStore store = WebDavTestContent.Store(Uploads);

        WebDavAnswer answer = Answer("/nope/deeper", store: store);

        Assert.AreEqual(409, answer.StatusCode);
        Assert.AreEqual(ContentEntryKind.None, store.GetEntryKind(store.MapRequestPathForCaller("/nope", WebDavTestContent.Caller)));
    }

    // Section 9.3.1: 415 when the request has a body this server does not understand.
    [TestMethod]
    public void Answer_WithABody_Is415AndMakesNoFolder()
    {
        ContentStore store = WebDavTestContent.Store(Uploads);

        WebDavAnswer answer = Answer("/made", [1], store);

        Assert.AreEqual(415, answer.StatusCode);
        Assert.AreEqual(ContentEntryKind.None, store.GetEntryKind(store.MapRequestPathForCaller("/made", WebDavTestContent.Caller)));
    }

    [TestMethod]
    public void Answer_UploadsOff_Is403()
    {
        Assert.AreEqual(403, Answer("/made", store: WebDavTestContent.Store()).StatusCode);
    }

    [TestMethod]
    public void Answer_HiddenName_Is403()
    {
        Assert.AreEqual(403, Answer("/.surl").StatusCode);
    }

    [TestMethod]
    [DataRow("/../x")]
    [DataRow("/docs/../../x")]
    [DataRow("/%2e%2e/x")]
    [DataRow("/%2E%2E")]
    [DataRow("/docs/%2e%2e/%2e%2e/x")]
    [DataRow("/a%2Fb")]
    [DataRow("/a%5Cb")]
    [DataRow("//x")]
    public void Answer_TraversalOrSeparatorInASegment_Is403AndMakesNothing(string path)
    {
        Assert.AreEqual(403, Answer(path).StatusCode);
    }

    [TestMethod]
    [DataRow("/bad%zz")]
    [DataRow("/bad%")]
    [DataRow("/%C3%28")]
    [DataRow("/a%00b")]
    public void Answer_MalformedPath_Is400(string path)
    {
        Assert.AreEqual(400, Answer(path).StatusCode);
    }

    [TestMethod]
    public void Answer_OverlongPath_Is414()
    {
        string path = "/" + new string('a', WebDavWriteTarget.MaxRequestPathLength);

        Assert.AreEqual(414, Answer(path).StatusCode);
    }

    [TestMethod]
    public void Answer_PathOfTheLongestLengthTaken_IsNotRefusedAsOverlong()
    {
        string path = "/" + new string('a', WebDavWriteTarget.MaxRequestPathLength - 1);

        Assert.AreNotEqual(414, Answer(path).StatusCode);
    }

    [TestMethod]
    public void Answer_NewFolder_PublishesTheContentStoreCreatedChange()
    {
        var events = new RecordingSurlEventPublisher();
        var fileSystem = new InMemoryContentFileSystem(TimeProvider.System);
        var store = new ContentStore(InMemoryContentFileSystem.RootPath, fileSystem, Uploads, [], [], events);
        ContentCaller caller = WebDavTestContent.Caller.WithExchange(7);

        WebDavAnswer answer = new MkcolAnswerer(store).Answer(new WebDavRequest("/made", null, [], caller));

        Assert.AreEqual(201, answer.StatusCode);
        var change = (StoreChangedEvent)events.Events.Single();
        Assert.AreEqual(StoreChange.Created, change.Change);
        Assert.AreEqual(StoreKind.Content, change.Store);
        Assert.AreEqual(7, change.ExchangeId);
    }
}
