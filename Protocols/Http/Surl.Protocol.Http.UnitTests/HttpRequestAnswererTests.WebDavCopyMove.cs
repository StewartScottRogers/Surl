using Surl.Content;
using Surl.HttpMessage;
using Surl.HttpServing;
using Surl.Protocol.Abstractions;
using Surl.WebDav;
using static Surl.Protocol.Http.HttpServerHarness;

namespace Surl.Protocol.Http;

/// <summary>
/// <c>COPY</c> and <c>MOVE</c> under <c>--webdav</c> and <c>--allow-uploads</c> reach <c>Surl.WebDav</c>'s <c>CopyMoveAnswerer</c>
/// (RFC 4918 sections 9.8 and 9.9, with the locks of section 7; ADR-0213; BL-2859). A success has no body: the <c>201</c> carries
/// <c>Content-Length: 0</c> and the <c>204</c> none (RFC 9110 section 8.6).
/// </summary>
public sealed partial class HttpRequestAnswererTests
{
    private Task<HttpAnswer> CopyOrMoveAsync(HttpRequestAnswerer answerer, string method, string source, string? destination, params KeyValuePair<string, string>[] more)
    {
        List<KeyValuePair<string, string>> fields = [.. more];
        if (destination is not null)
        {
            fields.Add(Field("Destination", destination));
        }

        return answerer.AnswerAsync(WebDavWriteRequest(method, source, null, [.. fields]), TestContext.CancellationToken);
    }

    [TestMethod]
    public async Task AnswerAsync_CopyOfAFileToANewDestination_Is201WithContentLengthZeroAndTheCopyIsStoredAndPublished()
    {
        var (answerer, fileSystem, _, events) = LockedUploadServer();

        var answer = await CopyOrMoveAsync(answerer, "COPY", "/" + LockedFileName, "/copy.bin");

        Assert.AreEqual(201, answer.Status.Code);
        Assert.IsFalse(answer.IsRefusal);
        Assert.AreSame(HttpAnswerBody.None, answer.Body);
        Assert.AreEqual("0", answer.Fields.Single(field => field.Key == "Content-Length").Value);
        CollectionAssert.AreEqual(OriginalLockedBytes, ReadStored(fileSystem, "copy.bin"));
        CollectionAssert.AreEqual(OriginalLockedBytes, ReadStored(fileSystem, LockedFileName));
        var change = events.Events.OfType<StoreChangedEvent>().Single();
        Assert.AreEqual("/copy.bin", change.Name);
        Assert.AreEqual(1L, change.ExchangeId);
    }

    [TestMethod]
    public async Task AnswerAsync_MoveOfAFile_Is201TheSourceIsGoneAndTheChangeIsPublishedOnTheExchange()
    {
        var (answerer, fileSystem, _, events) = LockedUploadServer();

        var answer = await CopyOrMoveAsync(answerer, "MOVE", "/" + LockedFileName, "/moved.bin");

        Assert.AreEqual(201, answer.Status.Code);
        Assert.AreEqual(ContentEntryKind.None, fileSystem.GetEntryKind(Path.Join(UploadRoot, LockedFileName)));
        CollectionAssert.AreEqual(OriginalLockedBytes, ReadStored(fileSystem, "moved.bin"));
        Assert.IsNotEmpty(events.Events.OfType<StoreChangedEvent>());
        Assert.IsTrue(events.Events.OfType<StoreChangedEvent>().All(change => change.ExchangeId == 1L));
    }

    [TestMethod]
    [DataRow("COPY")]
    [DataRow("MOVE")]
    public async Task AnswerAsync_CopyOrMoveOverAnExistingFile_Is204WithNoContentLengthAndReplacesIt(string method)
    {
        var (answerer, fileSystem, _, _) = LockedUploadServer();
        WriteStored(fileSystem, "other.bin", "other");

        var answer = await CopyOrMoveAsync(answerer, method, "/" + LockedFileName, "/other.bin");

        Assert.AreEqual(204, answer.Status.Code);
        Assert.AreSame(HttpAnswerBody.None, answer.Body);
        Assert.IsFalse(answer.Fields.Any(field => field.Key == "Content-Length"));
        CollectionAssert.AreEqual(OriginalLockedBytes, ReadStored(fileSystem, "other.bin"));
    }

    [TestMethod]
    [DataRow("COPY")]
    [DataRow("MOVE")]
    public async Task AnswerAsync_CopyOrMoveWithOverwriteFalseOverAnExistingFile_Is412AndChangesNothing(string method)
    {
        var (answerer, fileSystem, _, events) = LockedUploadServer();
        WriteStored(fileSystem, "other.bin", "other");

        var answer = await CopyOrMoveAsync(answerer, method, "/" + LockedFileName, "/other.bin", Field("Overwrite", "F"));

        Assert.AreEqual(412, answer.Status.Code);
        CollectionAssert.AreEqual("other"u8.ToArray(), ReadStored(fileSystem, "other.bin"));
        CollectionAssert.AreEqual(OriginalLockedBytes, ReadStored(fileSystem, LockedFileName));
        Assert.IsEmpty(events.Events.OfType<StoreChangedEvent>());
    }

    [TestMethod]
    [DataRow("COPY")]
    [DataRow("MOVE")]
    public async Task AnswerAsync_CopyOrMoveToAnotherAuthority_Is502AndChangesNothing(string method)
    {
        var (answerer, fileSystem, _, _) = LockedUploadServer();

        var answer = await CopyOrMoveAsync(answerer, method, "/" + LockedFileName, "http://elsewhere.test/copy.bin");

        Assert.AreEqual(502, answer.Status.Code);
        Assert.AreEqual(ContentEntryKind.None, fileSystem.GetEntryKind(Path.Join(UploadRoot, "copy.bin")));
        Assert.AreEqual(ContentEntryKind.File, fileSystem.GetEntryKind(Path.Join(UploadRoot, LockedFileName)));
    }

    [TestMethod]
    public async Task AnswerAsync_CopyToAnAbsoluteDestinationOnTheRequestAuthority_Is201()
    {
        var (answerer, fileSystem, _, _) = LockedUploadServer();

        var answer = await CopyOrMoveAsync(answerer, "COPY", "/" + LockedFileName, "http://example.test/copy.bin");

        Assert.AreEqual(201, answer.Status.Code);
        CollectionAssert.AreEqual(OriginalLockedBytes, ReadStored(fileSystem, "copy.bin"));
    }

    [TestMethod]
    public async Task AnswerAsync_CopyWithAHostFieldAndAnAbsoluteDestination_JudgesTheDestinationByTheHostField()
    {
        var (answerer, fileSystem, _, _) = LockedUploadServer();

        var accepted = await CopyOrMoveAsync(answerer, "COPY", "/" + LockedFileName, "http://host.test:8080/copy.bin", Field("Host", "host.test:8080"));
        var refused = await CopyOrMoveAsync(answerer, "COPY", "/" + LockedFileName, "http://example.test/again.bin", Field("Host", "host.test:8080"));

        Assert.AreEqual(201, accepted.Status.Code);
        Assert.AreEqual(502, refused.Status.Code);
        Assert.AreEqual(ContentEntryKind.None, fileSystem.GetEntryKind(Path.Join(UploadRoot, "again.bin")));
    }

    [TestMethod]
    [DataRow("COPY")]
    [DataRow("MOVE")]
    public async Task AnswerAsync_CopyOrMoveWithNoDestination_Is400(string method)
    {
        var (answerer, _, _, _) = LockedUploadServer();

        var answer = await CopyOrMoveAsync(answerer, method, "/" + LockedFileName, null);

        Assert.AreEqual(400, answer.Status.Code);
    }

    [TestMethod]
    [DataRow("COPY")]
    [DataRow("MOVE")]
    public async Task AnswerAsync_CopyOrMoveUnderAMissingFolder_Is409(string method)
    {
        var (answerer, _, _, _) = LockedUploadServer();

        var answer = await CopyOrMoveAsync(answerer, method, "/" + LockedFileName, "/missing/copy.bin");

        Assert.AreEqual(409, answer.Status.Code);
    }

    [TestMethod]
    [DataRow("COPY", "/../escape.bin")]
    [DataRow("MOVE", "/../escape.bin")]
    [DataRow("COPY", "/docs/../../escape.bin")]
    [DataRow("MOVE", "/%2e%2e/escape.bin")]
    [DataRow("COPY", "/docs/%2E%2E/%2e%2e/escape.bin")]
    [DataRow("MOVE", "http://example.test/../escape.bin")]
    [DataRow("COPY", "/docs/..%2f..%2fescape.bin")]
    [DataRow("MOVE", "/..\\escape.bin")]
    public async Task AnswerAsync_CopyOrMoveToADestinationOutsideTheServedRoot_IsRefusedAndNothingIsWrittenOutsideIt(string method, string destination)
    {
        var (answerer, fileSystem, _, events) = LockedUploadServer();

        var answer = await CopyOrMoveAsync(answerer, method, "/" + LockedFileName, destination);

        Assert.IsGreaterThanOrEqualTo(400, answer.Status.Code);
        Assert.AreEqual(ContentEntryKind.None, fileSystem.GetEntryKind(Path.GetFullPath(Path.Join(UploadRoot, "..", "escape.bin"))));
        Assert.AreEqual(ContentEntryKind.None, fileSystem.GetEntryKind(Path.Join(UploadRoot, "escape.bin")));
        Assert.AreEqual(ContentEntryKind.File, fileSystem.GetEntryKind(Path.Join(UploadRoot, LockedFileName)));
        Assert.IsEmpty(events.Events.OfType<StoreChangedEvent>());
    }

    [TestMethod]
    [DataRow("COPY")]
    [DataRow("MOVE")]
    public async Task AnswerAsync_CopyOrMoveOfASourceOutsideTheServedRoot_IsRefusedAndTouchesNothing(string method)
    {
        var (answerer, fileSystem, _, _) = LockedUploadServer();

        var answer = await CopyOrMoveAsync(answerer, method, "/../up.bin", "/copy.bin");

        Assert.IsGreaterThanOrEqualTo(400, answer.Status.Code);
        Assert.AreEqual(ContentEntryKind.None, fileSystem.GetEntryKind(Path.Join(UploadRoot, "copy.bin")));
    }

    [TestMethod]
    public async Task AnswerAsync_MoveOfALockedFileWithoutIf_Is423AndTheFileStands()
    {
        var (answerer, fileSystem, state, events) = LockedUploadServer();
        GrantLock(state, "/" + LockedFileName, deep: false);

        var answer = await CopyOrMoveAsync(answerer, "MOVE", "/" + LockedFileName, "/moved.bin");

        Assert.AreEqual(423, answer.Status.Code);
        Assert.AreEqual(ContentEntryKind.File, fileSystem.GetEntryKind(Path.Join(UploadRoot, LockedFileName)));
        Assert.AreEqual(ContentEntryKind.None, fileSystem.GetEntryKind(Path.Join(UploadRoot, "moved.bin")));
        Assert.IsEmpty(events.Events.OfType<StoreChangedEvent>());
    }

    [TestMethod]
    public async Task AnswerAsync_MoveOfALockedFileWithItsTokenInIf_Is201()
    {
        var (answerer, fileSystem, state, _) = LockedUploadServer();
        var token = GrantLock(state, "/" + LockedFileName, deep: false);

        var answer = await CopyOrMoveAsync(answerer, "MOVE", "/" + LockedFileName, "/moved.bin", Field("If", $"(<{token}>)"));

        Assert.AreEqual(201, answer.Status.Code);
        Assert.AreEqual(ContentEntryKind.None, fileSystem.GetEntryKind(Path.Join(UploadRoot, LockedFileName)));
    }

    [TestMethod]
    public async Task AnswerAsync_CopyOfALockedFile_IsServedAsTheSourceIsOnlyRead()
    {
        var (answerer, fileSystem, state, _) = LockedUploadServer();
        GrantLock(state, "/" + LockedFileName, deep: false);

        var answer = await CopyOrMoveAsync(answerer, "COPY", "/" + LockedFileName, "/copy.bin");

        Assert.AreEqual(201, answer.Status.Code);
        CollectionAssert.AreEqual(OriginalLockedBytes, ReadStored(fileSystem, "copy.bin"));
    }

    [TestMethod]
    public async Task AnswerAsync_CopyIntoALockedFolder_Is423UnlessIfSubmitsTheTokenForIt()
    {
        var (answerer, fileSystem, state, _) = LockedUploadServer();
        var token = GrantLock(state, "/docs", deep: true);

        var refused = await CopyOrMoveAsync(answerer, "COPY", "/" + LockedFileName, "/docs/copy.bin");
        var allowed = await CopyOrMoveAsync(answerer, "COPY", "/" + LockedFileName, "/docs/copy.bin", Field("If", $"<http://example.test/docs/copy.bin> (<{token}>)"));

        Assert.AreEqual(423, refused.Status.Code);
        Assert.AreEqual(201, allowed.Status.Code);
        CollectionAssert.AreEqual(OriginalLockedBytes, ReadStored(fileSystem, "docs/copy.bin"));
    }

    [TestMethod]
    public async Task AnswerAsync_CopyOfAFolder_CopiesItsMembersAs201()
    {
        var (answerer, fileSystem, _, _) = LockedUploadServer();
        WriteStored(fileSystem, "docs/inner.txt", "inner");

        var answer = await CopyOrMoveAsync(answerer, "COPY", "/docs", "/docs2", Field("Depth", "infinity"));

        Assert.AreEqual(201, answer.Status.Code);
        CollectionAssert.AreEqual("inner"u8.ToArray(), ReadStored(fileSystem, "docs2/inner.txt"));
    }

    [TestMethod]
    [DataRow("COPY")]
    [DataRow("MOVE")]
    public async Task AnswerAsync_CopyOrMoveWithoutAllowUploads_Is405WithTheReadOnlyAllowAsAPutIs(string method)
    {
        var answer = await WebDavAnswerer().AnswerAsync(WebDavWriteRequest(method, "/file.txt", null, Field("Destination", "/copy.txt")), TestContext.CancellationToken);

        Assert.AreEqual(405, answer.Status.Code);
        Assert.IsTrue(answer.IsRefusal);
        Assert.AreEqual("OPTIONS, GET, HEAD, PROPFIND", answer.Fields.Single(field => field.Key == "Allow").Value);
    }

    [TestMethod]
    [DataRow("COPY")]
    [DataRow("MOVE")]
    public async Task AnswerAsync_CopyOrMoveWithoutALogin_Is401AndTouchesNothing(string method)
    {
        var policy = new UnitTestAuthenticationPolicy(_ => new HttpAuthenticationVerdict(HttpAuthenticationOutcome.Challenge, [BasicChallenge], null));
        var (answerer, fileSystem, _, _) = LockedUploadServer(policy: policy);

        var answer = await CopyOrMoveAsync(answerer, method, "/" + LockedFileName, "/copy.bin");

        Assert.AreEqual(401, answer.Status.Code);
        Assert.AreEqual(ContentEntryKind.None, fileSystem.GetEntryKind(Path.Join(UploadRoot, "copy.bin")));
        Assert.AreEqual(ContentEntryKind.File, fileSystem.GetEntryKind(Path.Join(UploadRoot, LockedFileName)));
    }

    [TestMethod]
    public async Task AnswerAsync_CopyWithAnyBody_DiscardsItAndStillCopies()
    {
        var (answerer, fileSystem, _, _) = LockedUploadServer();
        var request = WebDavWriteRequest("COPY", "/" + LockedFileName, new UnitTestCopyingRequestBody("<D:propertybehavior xmlns:D=\"DAV:\"><D:omit/></D:propertybehavior>"u8.ToArray()), Field("Destination", "/copy.bin"));

        var answer = await answerer.AnswerAsync(request, TestContext.CancellationToken);

        Assert.AreEqual(201, answer.Status.Code);
        CollectionAssert.AreEqual(OriginalLockedBytes, ReadStored(fileSystem, "copy.bin"));
    }

    [TestMethod]
    public async Task AnswerAsync_CopyAndMoveWithNoLockState_AreServedWithoutTheLocks()
    {
        var (answerer, fileSystem, _, _) = LockedUploadServer(stateOn: false);

        var copied = await CopyOrMoveAsync(answerer, "COPY", "/" + LockedFileName, "/copy.bin");
        var moved = await CopyOrMoveAsync(answerer, "MOVE", "/copy.bin", "/moved.bin");

        Assert.AreEqual(201, copied.Status.Code);
        Assert.AreEqual(201, moved.Status.Code);
        Assert.AreEqual(ContentEntryKind.None, fileSystem.GetEntryKind(Path.Join(UploadRoot, "copy.bin")));
    }

    [TestMethod]
    public async Task AnswerAsync_OptionsWithUploadsAndLocks_AdvertisesCopyAndMoveInTheAllowField()
    {
        var answerer = WebDavAnswerer(uploads: true, state: new WebDavState(new FixedTimeProvider(Now)));

        var answer = await answerer.AnswerAsync(Request("OPTIONS", "*"), TestContext.CancellationToken);

        StringAssert.Contains(answer.Fields.Single(field => field.Key == "Allow").Value, "DELETE, COPY, MOVE, PROPFIND");
    }
}
