using System.Globalization;
using System.Text;
using Surl.Content;
using Surl.HttpMessage;
using Surl.HttpServing;
using Surl.Protocol.Abstractions;
using Surl.WebDav;
using static Surl.Protocol.Http.HttpServerHarness;

namespace Surl.Protocol.Http;

/// <summary>
/// tus 1.0.0 resumable uploads (ADR-0221, BL-2724): creation, <c>HEAD</c>, <c>PATCH</c>, termination, expiry and the events.
/// Request bytes are written from https://tus.io/protocols/resumable-upload, Core Protocol and Creation.
/// </summary>
public sealed partial class HttpRequestAnswererTests
{
    private const string FirstUploadUrl = "/.surl-uploads/01010101010101010101010101010101";

    private const string OffsetStream = "application/offset+octet-stream";

    private static readonly byte[] TenBytesOfTus = "0123456789"u8.ToArray();

    [TestMethod]
    public async Task AnswerAsync_OptionsWithResumableUploads_AnswersTheTusCapabilities()
    {
        var tus = new TusHarness(this);

        var answer = await tus.SendAsync("OPTIONS", "/anything");

        Assert.AreEqual(204, answer.Status.Code);
        Assert.AreEqual("1.0.0", FieldOf(answer, "Tus-Resumable"));
        Assert.AreEqual("1.0.0", FieldOf(answer, "Tus-Version"));
        Assert.AreEqual("creation,creation-with-upload,creation-defer-length,expiration,termination,checksum,concatenation", FieldOf(answer, "Tus-Extension"));
        Assert.AreEqual("sha1", FieldOf(answer, "Tus-Checksum-Algorithm"));
        Assert.AreEqual("GET, HEAD, OPTIONS, PUT, POST", FieldOf(answer, "Allow"));
        Assert.AreEqual(ExchangeLimits.Default.MaxUploadBytes.ToString(CultureInfo.InvariantCulture), FieldOf(answer, "Tus-Max-Size"));
        Assert.IsNull(FieldOf(answer, "DAV"));
    }

    [TestMethod]
    public async Task AnswerAsync_OptionsOfAnUploadUrlWithNoLimitAndWebDav_NamesTheUploadMethodsAndDav()
    {
        var tus = new TusHarness(this) { Limits = ExchangeLimits.Default with { MaxUploadBytes = 0 }, WithWebDav = true };

        var upload = await tus.SendAsync("OPTIONS", FirstUploadUrl);
        var served = await tus.SendAsync("OPTIONS", "/file.txt");

        Assert.AreEqual("HEAD, PATCH, DELETE, OPTIONS", FieldOf(upload, "Allow"));
        Assert.IsNull(FieldOf(upload, "Tus-Max-Size"));
        Assert.AreEqual("1", FieldOf(upload, "DAV"));
        Assert.AreEqual("OPTIONS, GET, HEAD, PUT, MKCOL, DELETE, COPY, MOVE, PROPFIND, POST", FieldOf(served, "Allow"));
    }

    [TestMethod]
    public async Task AnswerAsync_OptionsWhoseBodyEndsEarly_IsRefusedWith400()
    {
        var tus = new TusHarness(this);

        var answer = await tus.SendAsync("OPTIONS", "/", body: new IncompleteDiscardBody());

        Assert.AreEqual(HttpStatus.BadRequest, answer.Status);
    }

    [TestMethod]
    public async Task AnswerAsync_OptionsWithABodyItCannotRead_IsAnsweredWithoutReadingIt()
    {
        var tus = new TusHarness(this);

        var answer = await tus.SendAsync("OPTIONS", "/", body: new UnitTestCopyingRequestBody([], isReadable: false));

        Assert.AreEqual(204, answer.Status.Code);
        Assert.IsTrue(answer.LeavesRequestBodyUnread);
    }

    [TestMethod]
    public async Task AnswerAsync_TusRequestsWithoutTheOptIn_AreAnsweredAsBefore()
    {
        var withoutBook = new TusHarness(this) { OptedIn = false };
        var withoutUploads = new TusHarness(this) { AllowsUploads = false };

        foreach (var tus in new[] { withoutBook, withoutUploads })
        {
            Assert.AreEqual(405, (await tus.SendAsync("OPTIONS", "/")).Status.Code);
            Assert.AreEqual(405, (await tus.SendAsync("POST", "/new.bin", Tus(("Upload-Length", "5")))).Status.Code);
        }
    }

    [TestMethod]
    public async Task AnswerAsync_PostWithoutTusResumable_IsTheUsual405()
    {
        var tus = new TusHarness(this);

        Assert.AreEqual(405, (await tus.SendAsync("POST", "/new.bin")).Status.Code);
    }

    [TestMethod]
    public async Task AnswerAsync_TusCreation_Is201WithALocationAndHeadReportsOffsetZero()
    {
        var tus = new TusHarness(this);

        var created = await tus.SendAsync("POST", "/new.bin", Tus(("Upload-Length", "10"), ("Upload-Metadata", "filename bmV3LmJpbg==,flag")));
        var head = await tus.SendAsync("HEAD", FirstUploadUrl, Tus());

        Assert.AreEqual(201, created.Status.Code);
        Assert.AreEqual(FirstUploadUrl, FieldOf(created, "Location"));
        Assert.AreEqual("1.0.0", FieldOf(created, "Tus-Resumable"));
        Assert.AreEqual("0", FieldOf(created, "Content-Length"));
        Assert.AreEqual(Now.AddHours(1).ToString("r", CultureInfo.InvariantCulture), FieldOf(created, "Upload-Expires"));
        Assert.AreEqual(200, head.Status.Code);
        Assert.AreEqual("0", FieldOf(head, "Upload-Offset"));
        Assert.AreEqual("10", FieldOf(head, "Upload-Length"));
        Assert.AreEqual("no-store", FieldOf(head, "Cache-Control"));
        Assert.AreEqual("filename bmV3LmJpbg==,flag", FieldOf(head, "Upload-Metadata"));
        Assert.AreEqual("1.0.0", FieldOf(head, "Tus-Resumable"));
        Assert.AreEqual(("created", FirstUploadUrl, 0L), tus.UploadChanges.Single());
    }

    [TestMethod]
    public async Task AnswerAsync_HeadOfAnUploadWithNoMetadata_SendsNone()
    {
        var tus = new TusHarness(this);
        await tus.SendAsync("POST", "/new.bin", Tus(("Upload-Length", "10")));

        var head = await tus.SendAsync("HEAD", FirstUploadUrl, Tus());

        Assert.IsNull(FieldOf(head, "Upload-Metadata"));
    }

    [TestMethod]
    public async Task AnswerAsync_PatchesThatReachTheLength_StoreTheFileAndPublishEachChange()
    {
        var tus = new TusHarness(this);
        await tus.SendAsync("POST", "/new.bin", Tus(("Upload-Length", "10")));

        var first = await tus.PatchAsync(FirstUploadUrl, 0, TenBytesOfTus[..4]);
        var head = await tus.SendAsync("HEAD", FirstUploadUrl, Tus());
        var wrongOffset = await tus.PatchAsync(FirstUploadUrl, 0, TenBytesOfTus[4..]);
        var second = await tus.PatchAsync(FirstUploadUrl, 4, TenBytesOfTus[4..]);
        var after = await tus.SendAsync("HEAD", FirstUploadUrl, Tus());

        Assert.AreEqual(204, first.Status.Code);
        Assert.AreEqual("4", FieldOf(first, "Upload-Offset"));
        Assert.AreEqual("1.0.0", FieldOf(first, "Tus-Resumable"));
        Assert.IsNotNull(FieldOf(first, "Upload-Expires"));
        Assert.AreEqual("4", FieldOf(head, "Upload-Offset"));
        Assert.AreEqual(409, wrongOffset.Status.Code);
        Assert.AreEqual(204, second.Status.Code);
        Assert.AreEqual("10", FieldOf(second, "Upload-Offset"));
        Assert.AreEqual(404, after.Status.Code);
        CollectionAssert.AreEqual(TenBytesOfTus, ReadStored(tus.FileSystem, "new.bin"));
        CollectionAssert.AreEqual(
            new[] { ("created", FirstUploadUrl, 0L), ("appended", FirstUploadUrl, 4L), ("appended", FirstUploadUrl, 6L), ("completed", FirstUploadUrl, 10L) },
            tus.UploadChanges.Select(change => (change.Change, change.Name, change.ByteCount!.Value)).ToArray());
    }

    [TestMethod]
    public async Task AnswerAsync_UploadSlidesItsExpiryOnAppendAndExpiresWhenLeftAlone()
    {
        var tus = new TusHarness(this);
        await tus.SendAsync("POST", "/new.bin", Tus(("Upload-Length", "10")));

        tus.Clock = Now.AddMinutes(50);
        await tus.PatchAsync(FirstUploadUrl, 0, TenBytesOfTus[..4]);
        tus.Clock = Now.AddMinutes(100);
        var stillThere = await tus.SendAsync("HEAD", FirstUploadUrl, Tus());
        tus.Clock = Now.AddMinutes(200);
        var gone = await tus.SendAsync("HEAD", FirstUploadUrl, Tus());

        Assert.AreEqual(200, stillThere.Status.Code);
        Assert.AreEqual(Now.AddMinutes(110).ToString("r", CultureInfo.InvariantCulture), FieldOf(stillThere, "Upload-Expires"));
        Assert.AreEqual(404, gone.Status.Code);
        Assert.AreEqual(("expired", FirstUploadUrl, (long?)null), tus.UploadChanges.Last());
    }

    [TestMethod]
    public async Task AnswerAsync_PatchCutShortByAReceivedBytesDrop_KeepsTheBytesAndAFurtherPatchCompletesTheFile()
    {
        var tus = new TusHarness(this);
        await tus.SendAsync("POST", "/new.bin", Tus(("Upload-Length", "10")));
        var cut = new ScriptedFaultPlan(new FaultRule("f1", FaultKind.Drop) { Stage = FaultStage.Command, Command = "PATCH", AfterReceivedBytes = 6 });

        var dropped = await tus.PatchAsync(FirstUploadUrl, 0, TenBytesOfTus, cut);
        var head = await tus.SendAsync("HEAD", FirstUploadUrl, Tus());
        var resumed = await tus.PatchAsync(FirstUploadUrl, 6, TenBytesOfTus[6..]);

        Assert.IsTrue(dropped.DropsExchange);
        Assert.AreEqual("6", FieldOf(head, "Upload-Offset"));
        Assert.AreEqual(204, resumed.Status.Code);
        CollectionAssert.AreEqual(TenBytesOfTus, ReadStored(tus.FileSystem, "new.bin"));
        Assert.AreEqual(1, tus.Events.Events.OfType<FaultAppliedEvent>().Count());
    }

    [TestMethod]
    public async Task AnswerAsync_PatchWhoseBodyBreaksPartWay_KeepsTheBytesThatArrivedAndIsRefused()
    {
        var tus = new TusHarness(this);
        await tus.SendAsync("POST", "/new.bin", Tus(("Upload-Length", "10")));

        var answer = await tus.PatchAsync(FirstUploadUrl, 0, TenBytesOfTus[..5], outcome: HttpRequestBodyDiscardOutcome.Incomplete);
        var head = await tus.SendAsync("HEAD", FirstUploadUrl, Tus());

        Assert.AreEqual(HttpStatus.BadRequest, answer.Status);
        Assert.AreEqual("5", FieldOf(head, "Upload-Offset"));
    }

    [TestMethod]
    public async Task AnswerAsync_PatchWhoseBodyGoesPastTheUploadLimit_IsRefusedAndKeepsNothing()
    {
        var tus = new TusHarness(this);
        await tus.SendAsync("POST", "/new.bin", Tus(("Upload-Length", "10")));

        var answer = await tus.PatchAsync(FirstUploadUrl, 0, TenBytesOfTus[..2], outcome: HttpRequestBodyDiscardOutcome.TooLarge);

        Assert.AreEqual(413, answer.Status.Code);
        Assert.AreEqual("0", FieldOf(await tus.SendAsync("HEAD", FirstUploadUrl, Tus()), "Upload-Offset"));
    }

    [TestMethod]
    public async Task AnswerAsync_PatchWithABodyPastTheLength_Is413AndKeepsItsOffset()
    {
        var tus = new TusHarness(this);
        await tus.SendAsync("POST", "/new.bin", Tus(("Upload-Length", "4")));

        var answer = await tus.PatchAsync(FirstUploadUrl, 0, TenBytesOfTus);

        Assert.AreEqual(413, answer.Status.Code);
        Assert.AreEqual("0", FieldOf(await tus.SendAsync("HEAD", FirstUploadUrl, Tus()), "Upload-Offset"));
    }

    [TestMethod]
    public async Task AnswerAsync_PatchWhenTheStagingLimitIsFull_Is507AndKeepsItsOffset()
    {
        var tus = new TusHarness(this) { StagedByteLimit = 5 };
        await tus.SendAsync("POST", "/new.bin", Tus(("Upload-Length", "10")));
        await tus.PatchAsync(FirstUploadUrl, 0, TenBytesOfTus[..5]);

        var answer = await tus.PatchAsync(FirstUploadUrl, 5, TenBytesOfTus[5..]);

        Assert.AreEqual(507, answer.Status.Code);
        Assert.AreEqual("5", FieldOf(await tus.SendAsync("HEAD", FirstUploadUrl, Tus()), "Upload-Offset"));
    }

    [TestMethod]
    public async Task AnswerAsync_UploadRemovedWhileItsBodyArrives_IsA404()
    {
        var tus = new TusHarness(this);
        await tus.SendAsync("POST", "/new.bin", Tus(("Upload-Length", "10")));

        var answer = await tus.PatchAsync(FirstUploadUrl, 0, TenBytesOfTus[..4], beforeCopy: () => tus.Book.Remove("01010101010101010101010101010101"));

        Assert.AreEqual(404, answer.Status.Code);
    }

    [TestMethod]
    public async Task AnswerAsync_PatchWithAnEmptyBody_AppendsNothing()
    {
        var tus = new TusHarness(this);
        await tus.SendAsync("POST", "/new.bin", Tus(("Upload-Length", "10")));

        var answer = await tus.SendAsync("PATCH", FirstUploadUrl, Tus(("Content-Type", OffsetStream), ("Upload-Offset", "0")));

        Assert.AreEqual(204, answer.Status.Code);
        Assert.AreEqual("0", FieldOf(answer, "Upload-Offset"));
    }

    [TestMethod]
    [DataRow("HEAD")]
    [DataRow("PATCH")]
    [DataRow("DELETE")]
    public async Task AnswerAsync_UploadRequestWithoutTusResumable_Is412NamingTheVersion(string method)
    {
        var tus = new TusHarness(this);
        await tus.SendAsync("POST", "/new.bin", Tus(("Upload-Length", "10")));

        var missing = await tus.SendAsync(method, FirstUploadUrl);
        var other = await tus.SendAsync(method, FirstUploadUrl, [new("Tus-Resumable", "0.2.2")]);

        Assert.AreEqual(412, missing.Status.Code);
        Assert.AreEqual("1.0.0", FieldOf(missing, "Tus-Version"));
        Assert.AreEqual(412, other.Status.Code);
    }

    [TestMethod]
    public async Task AnswerAsync_CreationWithAnotherTusVersion_Is412()
    {
        var tus = new TusHarness(this);

        var answer = await tus.SendAsync("POST", "/new.bin", [new("Tus-Resumable", "0.2.2"), new("Upload-Length", "5")]);

        Assert.AreEqual(412, answer.Status.Code);
        Assert.AreEqual("1.0.0", FieldOf(answer, "Tus-Version"));
    }

    [TestMethod]
    [DataRow("HEAD")]
    [DataRow("DELETE")]
    [DataRow("PATCH")]
    public async Task AnswerAsync_UnknownUpload_Is404(string method)
    {
        var tus = new TusHarness(this);

        var answer = await tus.SendAsync(method, "/.surl-uploads/nothing", Tus());

        Assert.AreEqual(404, answer.Status.Code);
    }

    [TestMethod]
    public async Task AnswerAsync_PatchWithAnotherContentType_Is415()
    {
        var tus = new TusHarness(this);
        await tus.SendAsync("POST", "/new.bin", Tus(("Upload-Length", "10")));

        var wrong = await tus.SendAsync("PATCH", FirstUploadUrl, Tus(("Content-Type", "text/plain"), ("Upload-Offset", "0")));
        var none = await tus.SendAsync("PATCH", FirstUploadUrl, Tus(("Upload-Offset", "0")));
        var withParameter = await tus.SendAsync("PATCH", FirstUploadUrl, Tus(("Content-Type", "Application/Offset+Octet-Stream; charset=x"), ("Upload-Offset", "0")));

        Assert.AreEqual(415, wrong.Status.Code);
        Assert.AreEqual(415, none.Status.Code);
        Assert.AreEqual(204, withParameter.Status.Code);
    }

    [TestMethod]
    public async Task AnswerAsync_PatchWithABadOffsetOrAnUnreadableBody_Is400()
    {
        var tus = new TusHarness(this);
        await tus.SendAsync("POST", "/new.bin", Tus(("Upload-Length", "10")));

        var missing = await tus.SendAsync("PATCH", FirstUploadUrl, Tus(("Content-Type", OffsetStream)));
        var negative = await tus.SendAsync("PATCH", FirstUploadUrl, Tus(("Content-Type", OffsetStream), ("Upload-Offset", "-1")));
        var unreadable = await tus.SendAsync("PATCH", FirstUploadUrl, Tus(("Content-Type", OffsetStream), ("Upload-Offset", "0")), new UnitTestCopyingRequestBody([], isReadable: false));

        Assert.AreEqual(400, missing.Status.Code);
        Assert.AreEqual(400, negative.Status.Code);
        Assert.AreEqual(400, unreadable.Status.Code);
    }

    [TestMethod]
    public async Task AnswerAsync_DeleteOfAnUpload_Is204AndEndsIt()
    {
        var tus = new TusHarness(this);
        await tus.SendAsync("POST", "/new.bin", Tus(("Upload-Length", "10")));

        var deleted = await tus.SendAsync("DELETE", FirstUploadUrl, Tus());
        var head = await tus.SendAsync("HEAD", FirstUploadUrl, Tus());

        Assert.AreEqual(204, deleted.Status.Code);
        Assert.AreEqual(404, head.Status.Code);
        Assert.AreEqual(("cancelled", FirstUploadUrl, (long?)null), tus.UploadChanges.Last());
    }

    [TestMethod]
    public async Task AnswerAsync_OtherMethodsOfAnUploadUrl_AreA405AndAGetIsA404()
    {
        var tus = new TusHarness(this);

        var put = await tus.SendAsync("PUT", FirstUploadUrl, Tus());
        var get = await tus.SendAsync("GET", FirstUploadUrl);

        Assert.AreEqual(405, put.Status.Code);
        Assert.AreEqual("HEAD, PATCH, DELETE, OPTIONS", FieldOf(put, "Allow"));
        Assert.AreEqual(404, get.Status.Code);
    }

    [TestMethod]
    [DataRow(null, DisplayName = "No length")]
    [DataRow("abc", DisplayName = "Not a number")]
    [DataRow("-1", DisplayName = "Negative")]
    public async Task AnswerAsync_CreationWithABadLength_Is400(string? length)
    {
        var tus = new TusHarness(this);

        var answer = await tus.SendAsync("POST", "/new.bin", length is null ? Tus() : Tus(("Upload-Length", length)));

        Assert.AreEqual(400, answer.Status.Code);
    }

    [TestMethod]
    [DataRow("filename", DisplayName = "A key with no value is an empty name")]
    [DataRow("a bm90,a bm90", DisplayName = "A repeated key")]
    [DataRow("a !!!", DisplayName = "Bad base64")]
    public async Task AnswerAsync_CreationWithBadMetadata_Is400(string metadata)
    {
        var tus = new TusHarness(this);

        var answer = await tus.SendAsync("POST", "/folder/", Tus(("Upload-Length", "5"), ("Upload-Metadata", metadata)));

        Assert.AreEqual(400, answer.Status.Code);
    }

    [TestMethod]
    public async Task AnswerAsync_CreationWithABodyThatIsNoOffsetStream_Is415()
    {
        var tus = new TusHarness(this);

        var answer = await tus.SendAsync("POST", "/new.bin", Tus(("Upload-Length", "5")), new UnitTestCopyingRequestBody("abc"u8.ToArray()));

        Assert.AreEqual(415, answer.Status.Code);
        Assert.IsTrue(answer.LeavesRequestBodyUnread);
    }

    [TestMethod]
    public async Task AnswerAsync_CreationPastTheUploadLimit_Is413NamingTheMaximum()
    {
        var tus = new TusHarness(this) { Limits = ExchangeLimits.Default with { MaxUploadBytes = 8 } };

        var answer = await tus.SendAsync("POST", "/new.bin", Tus(("Upload-Length", "9")));

        Assert.AreEqual(413, answer.Status.Code);
        Assert.AreEqual("8", FieldOf(answer, "Tus-Max-Size"));
    }

    [TestMethod]
    public async Task AnswerAsync_CreationWithNoUploadLimit_AcceptsAnyLength()
    {
        var tus = new TusHarness(this) { Limits = ExchangeLimits.Default with { MaxUploadBytes = 0 } };

        var answer = await tus.SendAsync("POST", "/new.bin", Tus(("Upload-Length", "99999999999")));

        Assert.AreEqual(201, answer.Status.Code);
    }

    [TestMethod]
    public async Task AnswerAsync_CreationAtAFolder_TakesTheFileNameFromTheMetadata()
    {
        var tus = new TusHarness(this);
        tus.FileSystem.CreateDirectory(Path.Join(UploadRoot, "folder"));
        var name = Convert.ToBase64String(Encoding.UTF8.GetBytes("my file.bin"));

        var created = await tus.SendAsync("POST", "/folder/", Tus(("Upload-Length", "3"), ("Upload-Metadata", $"filename {name}")));
        await tus.PatchAsync(FirstUploadUrl, 0, "abc"u8.ToArray());

        Assert.AreEqual(201, created.Status.Code);
        CollectionAssert.AreEqual("abc"u8.ToArray(), ReadStored(tus.FileSystem, Path.Join("folder", "my file.bin")));
    }

    [TestMethod]
    [DataRow(null, DisplayName = "No metadata")]
    [DataRow("other YQ==", DisplayName = "No filename key")]
    [DataRow("filename Li4v", DisplayName = "A path")]
    public async Task AnswerAsync_CreationAtAFolderWithoutAPlainFileName_Is400(string? metadata)
    {
        var tus = new TusHarness(this);

        var answer = await tus.SendAsync("POST", "/", metadata is null ? Tus(("Upload-Length", "3")) : Tus(("Upload-Length", "3"), ("Upload-Metadata", metadata)));

        Assert.AreEqual(400, answer.Status.Code);
    }

    [TestMethod]
    [DataRow("/missing/new.bin", 409)]
    [DataRow("/../escape.bin", 403)]
    public async Task AnswerAsync_CreationWhereNoFileCanGo_IsRefusedAsAPutIsAndMakesNoUpload(string target, int status)
    {
        var tus = new TusHarness(this);

        var answer = await tus.SendAsync("POST", target, Tus(("Upload-Length", "3")));

        Assert.AreEqual(status, answer.Status.Code);
        Assert.AreEqual("1.0.0", FieldOf(answer, "Tus-Resumable"));
        Assert.IsEmpty(tus.Book.Ids);
    }

    [TestMethod]
    public async Task AnswerAsync_CreationWhenSixtyFourUploadsAreInProgress_Is507()
    {
        var tus = new TusHarness(this);
        for (var count = 0; count < ResumableUploads.MaxUploads; count++)
        {
            Assert.AreEqual(201, (await tus.SendAsync("POST", "/new.bin", Tus(("Upload-Length", "3")))).Status.Code);
        }

        var answer = await tus.SendAsync("POST", "/new.bin", Tus(("Upload-Length", "3")));

        Assert.AreEqual(507, answer.Status.Code);
        Assert.HasCount(ResumableUploads.MaxUploads, tus.Book.Ids);
    }

    [TestMethod]
    public async Task AnswerAsync_CreationOfAZeroLengthUpload_StoresAnEmptyFileAtOnce()
    {
        var tus = new TusHarness(this);

        var created = await tus.SendAsync("POST", "/empty.bin", Tus(("Upload-Length", "0")));

        Assert.AreEqual(201, created.Status.Code);
        Assert.IsEmpty(ReadStored(tus.FileSystem, "empty.bin"));
        Assert.AreEqual(404, (await tus.SendAsync("HEAD", FirstUploadUrl, Tus())).Status.Code);
        CollectionAssert.AreEqual(new[] { "created", "completed" }, tus.UploadChanges.Select(change => change.Change).ToArray());
    }

    [TestMethod]
    public async Task AnswerAsync_ZeroLengthUploadTheStoreRefusesAsOutOfSpace_Is507AndCancelled()
    {
        var faults = new ScriptedFaultPlan(new FaultRule("f1", FaultKind.OutOfSpace) { Listener = "http://127.0.0.1:18050/" });
        var tus = new TusHarness(this) { StoreFaults = faults };

        var created = await tus.SendAsync("POST", "/empty.bin", Tus(("Upload-Length", "0")));

        Assert.AreEqual(507, created.Status.Code);
        Assert.AreEqual("cancelled", tus.UploadChanges.Last().Change);
    }

    [TestMethod]
    public async Task AnswerAsync_FinishedUploadTheStoreRefusesAsPastItsLimit_Is413AndTheUploadIsGone()
    {
        var tus = new TusHarness(this) { StoreMaxUploadBytes = 8 };
        await tus.SendAsync("POST", "/new.bin", Tus(("Upload-Length", "10")));

        var answer = await tus.PatchAsync(FirstUploadUrl, 0, TenBytesOfTus);

        Assert.AreEqual(413, answer.Status.Code);
        Assert.AreEqual(404, (await tus.SendAsync("HEAD", FirstUploadUrl, Tus())).Status.Code);
        Assert.AreEqual("cancelled", tus.UploadChanges.Last().Change);
    }

    [TestMethod]
    public async Task AnswerAsync_FinishedUploadWhoseDestinationBecameAFolder_Is409AndTheUploadIsGone()
    {
        var tus = new TusHarness(this);
        await tus.SendAsync("POST", "/new.bin", Tus(("Upload-Length", "10")));
        tus.FileSystem.CreateDirectory(Path.Join(UploadRoot, "new.bin"));

        var answer = await tus.PatchAsync(FirstUploadUrl, 0, TenBytesOfTus);

        Assert.AreEqual(409, answer.Status.Code);
        Assert.AreEqual("1.0.0", FieldOf(answer, "Tus-Resumable"));
        Assert.AreEqual("cancelled", tus.UploadChanges.Last().Change);
    }

    [TestMethod]
    public async Task AnswerAsync_FinishedUploadTheFileSystemRefusesToRename_Is403AndTheUploadIsGone()
    {
        var tus = new TusHarness(this);
        await tus.SendAsync("POST", "/new.bin", Tus(("Upload-Length", "10")));
        tus.Marking.MoveFailure = new UnauthorizedAccessException();

        var answer = await tus.PatchAsync(FirstUploadUrl, 0, TenBytesOfTus);

        Assert.AreEqual(403, answer.Status.Code);
        Assert.AreEqual("cancelled", tus.UploadChanges.Last().Change);
    }

    [TestMethod]
    public void ResumableUploads_LifetimeOfZero_IsRefused() =>
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new ResumableUploads(TimeSpan.Zero));

    [TestMethod]
    public void ResumableUploads_RoomForAnUnknownUpload_IsZero() =>
        Assert.AreEqual(0L, new ResumableUploads(ResumableUploads.DefaultLifetime).RoomFor("none"));

    [TestMethod]
    [DataRow("a YQ==,b Yg==", true, 2)]
    [DataRow("", true, 0)]
    [DataRow(null, true, 0)]
    [DataRow("a YQ== extra", false, 0)]
    [DataRow(" YQ==", false, 0)]
    public void TusUploadMetadata_TryRead_AcceptsPairsAndRefusesTheRest(string? text, bool isValid, int count)
    {
        Assert.AreEqual(isValid, TusUploadMetadata.TryRead(text, out var values) && values.Count == count);
    }

    [TestMethod]
    [DataRow("filename bm90ZS50eHQ=", "note.txt")]
    [DataRow("filename", null)]
    [DataRow("other YQ==", null)]
    [DataRow("filename YS4uYg==", null)]
    [DataRow("filename YS9i", null)]
    [DataRow("filename YVxi", null)]
    [DataRow("filename YQBi", null)]
    public void TusUploadMetadata_PlainFileNameOf_AcceptsOnlyAPlainName(string text, string? expected)
    {
        Assert.IsTrue(TusUploadMetadata.TryRead(text, out var values));

        Assert.AreEqual(expected, TusUploadMetadata.PlainFileNameOf(values));
    }

    [TestMethod]
    public void TusUploadMetadata_PlainFileNameOf_RefusesANameOver255Bytes()
    {
        var text = "filename " + Convert.ToBase64String(new byte[256]);
        Assert.IsTrue(TusUploadMetadata.TryRead(text, out var values));

        Assert.IsNull(TusUploadMetadata.PlainFileNameOf(values));
    }

    private static KeyValuePair<string, string>[] Tus(params (string Name, string Value)[] more) =>
        [new("Tus-Resumable", "1.0.0"), .. more.Select(field => new KeyValuePair<string, string>(field.Name, field.Value))];

    private static string? FieldOf(HttpAnswer answer, string name) =>
        answer.Fields.Where(field => string.Equals(field.Key, name, StringComparison.OrdinalIgnoreCase)).Select(field => field.Value).FirstOrDefault();

    // One instance's worth of resumable uploads: a book, a store and an event stream shared by every request a test sends.
    private sealed class TusHarness(HttpRequestAnswererTests tests)
    {
        private readonly RecordingSurlEventPublisher events = new();

        private readonly CountingIdentifierRandom identifiers = new();

        private InMemoryContentFileSystem? fileSystem;

        private UnitTestReadOnlyMarkingContentFileSystem? marking;

        private ResumableUploads? book;

        private ContentStore? store;

        public bool OptedIn { get; init; } = true;

        public bool AllowsUploads { get; init; } = true;

        public bool WithWebDav { get; init; }

        public ExchangeLimits Limits { get; init; } = ExchangeLimits.Default;

        public long StagedByteLimit { get; init; } = ResumableUploads.MaxStagedBytes;

        public long StoreMaxUploadBytes { get; init; } = ContentExposureOptions.DefaultMaxUploadBytes;

        public IFaultPlan StoreFaults { get; init; } = EmptyFaultPlan.Instance;

        public DateTimeOffset Clock { get; set; } = Now;

        public RecordingSurlEventPublisher Events => events;

        public InMemoryContentFileSystem FileSystem => fileSystem ??= new InMemoryContentFileSystem(new FixedTimeProvider(Now));

        public UnitTestReadOnlyMarkingContentFileSystem Marking => marking ??= new UnitTestReadOnlyMarkingContentFileSystem(FileSystem);

        public ResumableUploads Book => book ??= new ResumableUploads(ResumableUploads.DefaultLifetime, StagedByteLimit);

        public IReadOnlyList<(string Change, string Name, long? ByteCount)> UploadChanges =>
        [
            .. events.Events.OfType<StoreChangedEvent>()
                .Where(change => change.Store == new StoreName("uploads"))
                .Select(change => (change.Change.Text, change.Name, change.ByteCount)),
        ];

        public Task<HttpAnswer> SendAsync(string method, string target, IReadOnlyList<KeyValuePair<string, string>>? fields = null, IHttpRequestBody? body = null, ScriptedFaultPlan? plan = null) =>
            AnswererFor(plan).AnswerAsync(
                new HttpRequest(method, target, "example.test", fields ?? [], body ?? new UnitTestRequestBody(isReadable: true, isAnnounced: false)),
                tests.TestContext.CancellationToken);

        public Task<HttpAnswer> PatchAsync(string target, long offset, byte[] bytes, ScriptedFaultPlan? plan = null, HttpRequestBodyDiscardOutcome outcome = HttpRequestBodyDiscardOutcome.Discarded, Action? beforeCopy = null) =>
            AnswererFor(plan).AnswerAsync(
                new HttpRequest("PATCH", target, "example.test", Tus(("Content-Type", OffsetStream), ("Upload-Offset", offset.ToString(CultureInfo.InvariantCulture))), new UnitTestCopyingRequestBody(bytes, outcome, beforeCopy: beforeCopy)),
                tests.TestContext.CancellationToken);

        private HttpRequestAnswerer AnswererFor(IFaultPlan? plan)
        {
            store ??= new ContentStore(UploadRoot, Marking, new ContentExposureOptions { AllowUploads = AllowsUploads, MaxUploadBytes = StoreMaxUploadBytes }, [], [], events, StoreFaults);
            var exchange = Context(new RecordingExchangeLog(), new FixedTimeProvider(Clock), tests.TestContext.CancellationToken, Limits)
                with
            { Events = events, Faults = plan ?? EmptyFaultPlan.Instance, Identifiers = identifiers };

            return new HttpRequestAnswerer(
                exchange,
                store,
                new AnonymousAuthenticationPolicy().StartHttpConnection(null),
                webDav: WithWebDav ? new PropfindAnswerer(store) : null,
                resumableUploads: OptedIn ? Book : null);
        }
    }

    // Each id it hands out is sixteen bytes of the next count: 01 01 ... then 02 02 ...
    private sealed class CountingIdentifierRandom : IIdentifierRandom
    {
        private byte count;

        public void NextBytes(Span<byte> destination) => destination.Fill(++count);
    }
}
