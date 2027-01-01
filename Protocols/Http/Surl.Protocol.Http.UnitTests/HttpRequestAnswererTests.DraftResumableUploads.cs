using System.Globalization;
using Surl.Content;
using Surl.Http2;
using Surl.HttpMessage;
using Surl.HttpServing;
using Surl.Protocol.Abstractions;
using static Surl.Protocol.Http.HttpServerHarness;

namespace Surl.Protocol.Http;

/// <summary>
/// The IETF resumable-upload draft at interop version 6, which is draft-ietf-httpbis-resumable-upload-05 (ADR-0221, BL-2725).
/// Request bytes are written from that revision: section 4 creation, 5 offset retrieval, 6 append, 7 cancellation, 8
/// header fields, 10.1 the mismatching-offset problem and 4 and 4.2 the <c>104</c>.
/// </summary>
public sealed partial class HttpRequestAnswererTests
{
    private const string PartialUpload = "application/partial-upload";

    private static KeyValuePair<string, string>[] Draft(params (string Name, string Value)[] more) =>
        [.. more.Select(field => new KeyValuePair<string, string>(field.Name, field.Value))];

    private static KeyValuePair<string, string>[] DraftCreation(params (string Name, string Value)[] more) =>
        Draft([("Upload-Complete", "?0"), ("Upload-Draft-Interop-Version", "6"), .. more]);

    private static Task<HttpAnswer> DraftPatchAsync(TusHarness harness, string target, string offset, string complete, byte[] bytes, HttpRequestBodyDiscardOutcome outcome = HttpRequestBodyDiscardOutcome.Discarded, string contentType = PartialUpload) =>
        harness.SendAsync("PATCH", target, Draft(("Content-Type", contentType), ("Upload-Offset", offset), ("Upload-Complete", complete)), new UnitTestCopyingRequestBody(bytes, outcome));

    [TestMethod]
    public async Task AnswerAsync_DraftCreationWithNothingElse_AnswersWhereTheUploadIsAndStoresNoFile()
    {
        var tus = new TusHarness(this);

        var answer = await tus.SendAsync("PUT", "/new.bin", DraftCreation());

        Assert.AreEqual(201, answer.Status.Code);
        Assert.AreEqual(FirstUploadUrl, FieldOf(answer, "Location"));
        Assert.AreEqual("0", FieldOf(answer, "Upload-Offset"));
        Assert.AreEqual("?0", FieldOf(answer, "Upload-Complete"));
        Assert.IsNull(FieldOf(answer, "Upload-Length"));
        Assert.IsNull(FieldOf(answer, "Tus-Resumable"));
        Assert.AreEqual($"min-size=0, max-size={ExchangeLimits.Default.MaxUploadBytes}, expires=3600", FieldOf(answer, "Upload-Limit"));
        Assert.AreEqual(ContentEntryKind.None, tus.FileSystem.GetEntryKind(Path.Join(UploadRoot, "new.bin")));
        CollectionAssert.AreEqual(new[] { ("created", FirstUploadUrl, 0L) }, tus.UploadChanges.Select(change => (change.Change, change.Name, change.ByteCount!.Value)).ToArray());
    }

    [TestMethod]
    public async Task AnswerAsync_DraftCreationNamingInteropVersion6_SendsThe104WithLocationAndTheVersion()
    {
        var tus = new TusHarness(this);

        var answer = await tus.SendAsync("PUT", "/new.bin", DraftCreation());

        var interim = answer.InterimResponses!.Single();
        Assert.AreEqual(104, interim.Status.Code);
        Assert.AreEqual("Upload Resumption Supported", interim.Status.ReasonPhrase);
        Assert.AreEqual(FirstUploadUrl, interim.Fields.Single(field => field.Key == "Location").Value);
        Assert.AreEqual("6", interim.Fields.Single(field => field.Key == "Upload-Draft-Interop-Version").Value);
        Assert.AreEqual("min-size=0, max-size=104857600, expires=3600", interim.Fields.Single(field => field.Key == "Upload-Limit").Value);
    }

    [TestMethod]
    [DataRow("5")]
    [DataRow(null)]
    public async Task AnswerAsync_DraftCreationNotNamingInteropVersion6_SendsNo104(string? version)
    {
        var tus = new TusHarness(this);
        var fields = version is null ? Draft(("Upload-Complete", "?0")) : Draft(("Upload-Complete", "?0"), ("Upload-Draft-Interop-Version", version));

        var answer = await tus.SendAsync("PUT", "/new.bin", fields);

        Assert.AreEqual(201, answer.Status.Code);
        Assert.IsNull(answer.InterimResponses);
    }

    [TestMethod]
    public async Task AnswerAsync_DraftCreationByPostWithLengthAndFirstBytes_StagesThemAndAnswersTheOffset()
    {
        var tus = new TusHarness(this) { Limits = ExchangeLimits.Default with { MaxUploadBytes = 0 } };

        var answer = await tus.SendAsync("POST", "/new.bin", DraftCreation(("Upload-Length", "10")), new UnitTestCopyingRequestBody(TenBytesOfTus[..4]));

        Assert.AreEqual(201, answer.Status.Code);
        Assert.AreEqual("4", FieldOf(answer, "Upload-Offset"));
        Assert.AreEqual("10", FieldOf(answer, "Upload-Length"));
        Assert.AreEqual("min-size=0, expires=3600", FieldOf(answer, "Upload-Limit"));
        CollectionAssert.AreEqual(new[] { "created", "appended" }, tus.UploadChanges.Select(change => change.Change).ToArray());
        CollectionAssert.AreEqual(TenBytesOfTus[..4], tus.Book.ReadStaged(FirstUploadUrl[ResumableUploadState.UrlPrefix.Length..]));
    }

    [TestMethod]
    public async Task AnswerAsync_PutWithoutTheDraftsFields_IsStoredAsBefore()
    {
        var tus = new TusHarness(this);

        var answer = await tus.SendAsync("PUT", "/plain.bin", [], new UnitTestCopyingRequestBody(TenBytesOfTus));

        Assert.AreEqual(201, answer.Status.Code);
        Assert.IsNull(FieldOf(answer, "Location"));
        CollectionAssert.AreEqual(TenBytesOfTus, ReadStored(tus.FileSystem, "plain.bin"));
        Assert.IsEmpty(tus.Book.Ids);
    }

    [TestMethod]
    public async Task AnswerAsync_PutThatSaysItIsComplete_IsStoredAsBefore()
    {
        var tus = new TusHarness(this);

        var answer = await tus.SendAsync("PUT", "/whole.bin", Draft(("Upload-Complete", "?1"), ("Upload-Draft-Interop-Version", "6")), new UnitTestCopyingRequestBody(TenBytesOfTus));

        Assert.AreEqual(201, answer.Status.Code);
        CollectionAssert.AreEqual(TenBytesOfTus, ReadStored(tus.FileSystem, "whole.bin"));
        Assert.IsEmpty(tus.Book.Ids);
    }

    // Section 17.1 (optimistic upload creation): the raw text of draft -05 has a client send Upload-Complete: ?1 with the whole file.
    private static KeyValuePair<string, string>[] OptimisticPut(params (string Name, string Value)[] more) =>
        Draft([("Upload-Complete", "?1"), ("Upload-Draft-Interop-Version", "6"), .. more]);

    private static ScriptedFaultPlan CutPutAfter(long received) =>
        new(new FaultRule("f1", FaultKind.Drop) { Stage = FaultStage.Command, Command = "PUT", AfterReceivedBytes = received });

    [TestMethod]
    public async Task AnswerAsync_PutThatSaysItIsCompleteAndIsCutByAFault_LeavesAnUploadThatAPatchFinishes()
    {
        var tus = new TusHarness(this);

        var dropped = await tus.SendAsync("PUT", "/whole.bin", OptimisticPut(("Upload-Length", "10")), new UnitTestCopyingRequestBody(TenBytesOfTus), CutPutAfter(6));
        var head = await tus.SendAsync("HEAD", FirstUploadUrl);
        var resumed = await DraftPatchAsync(tus, FirstUploadUrl, "6", "?1", TenBytesOfTus[6..]);

        Assert.IsTrue(dropped.DropsExchange);
        Assert.AreEqual(204, head.Status.Code);
        Assert.AreEqual("6", FieldOf(head, "Upload-Offset"));
        Assert.AreEqual("?0", FieldOf(head, "Upload-Complete"));
        Assert.AreEqual("10", FieldOf(head, "Upload-Length"));
        Assert.AreEqual(201, resumed.Status.Code);
        CollectionAssert.AreEqual(TenBytesOfTus, ReadStored(tus.FileSystem, "whole.bin"));
        CollectionAssert.AreEqual(new[] { ("created", FirstUploadUrl, 0L), ("appended", FirstUploadUrl, 6L) }, tus.UploadChanges.Take(2).Select(change => (change.Change, change.Name, change.ByteCount!.Value)).ToArray());
    }

    [TestMethod]
    public async Task AnswerAsync_PutThatSaysItIsCompleteAndIsCutBeforeAnyByte_LeavesAnUploadAtOffsetZero()
    {
        var tus = new TusHarness(this);

        var dropped = await tus.SendAsync("PUT", "/whole.bin", OptimisticPut(("Upload-Length", "x")), new UnitTestCopyingRequestBody(TenBytesOfTus), CutPutAfter(0));
        var head = await tus.SendAsync("HEAD", FirstUploadUrl);

        Assert.IsTrue(dropped.DropsExchange);
        Assert.AreEqual("0", FieldOf(head, "Upload-Offset"));
        Assert.IsNull(FieldOf(head, "Upload-Length"));
    }

    [TestMethod]
    public async Task AnswerAsync_PutThatSaysItIsCompleteWhoseBodyBreaksPartWay_IsRefusedAndKeepsTheBytesThatArrived()
    {
        var tus = new TusHarness(this);

        var answer = await tus.SendAsync("PUT", "/whole.bin", OptimisticPut(), new UnitTestCopyingRequestBody(TenBytesOfTus[..5], HttpRequestBodyDiscardOutcome.Incomplete));
        var head = await tus.SendAsync("HEAD", FirstUploadUrl);

        Assert.AreEqual(HttpStatus.BadRequest, answer.Status);
        Assert.AreEqual("5", FieldOf(head, "Upload-Offset"));
    }

    [TestMethod]
    public async Task AnswerAsync_PutThatSaysItIsCompleteAndIsCutWhileTheBookIsFull_LeavesNoUpload()
    {
        var tus = new TusHarness(this);
        for (var number = 0; number < ResumableUploads.MaxUploads; number++)
        {
            tus.Book.Create($"id{number}", "/x.bin", 1, null, Now);
        }

        var dropped = await tus.SendAsync("PUT", "/whole.bin", OptimisticPut(), new UnitTestCopyingRequestBody(TenBytesOfTus), CutPutAfter(6));

        Assert.IsTrue(dropped.DropsExchange);
        Assert.HasCount(ResumableUploads.MaxUploads, tus.Book.Ids);
        Assert.IsEmpty(tus.UploadChanges);
    }

    [TestMethod]
    public async Task AnswerAsync_PutThatSaysItIsCompleteAndIsCutPastItsUploadLength_LeavesNothingBehind()
    {
        var tus = new TusHarness(this);

        var dropped = await tus.SendAsync("PUT", "/whole.bin", OptimisticPut(("Upload-Length", "2")), new UnitTestCopyingRequestBody(TenBytesOfTus), CutPutAfter(6));

        Assert.IsTrue(dropped.DropsExchange);
        Assert.IsEmpty(tus.Book.Ids);
        CollectionAssert.AreEqual(new[] { "created", "cancelled" }, tus.UploadChanges.Select(change => change.Change).ToArray());
    }

    [TestMethod]
    public async Task AnswerAsync_PutThatSaysItIsCompleteAndIsCutPastTheStagingLimit_IsNotRecorded()
    {
        var tus = new TusHarness(this) { StagedByteLimit = 3 };

        var dropped = await tus.SendAsync("PUT", "/whole.bin", OptimisticPut(), new UnitTestCopyingRequestBody(TenBytesOfTus), CutPutAfter(6));

        Assert.IsTrue(dropped.DropsExchange);
        Assert.IsEmpty(tus.Book.Ids);
    }

    [TestMethod]
    public async Task AnswerAsync_PostThatSaysItIsComplete_IsAnsweredAsBeforeAndRecordsNothing()
    {
        var tus = new TusHarness(this);

        var answer = await tus.SendAsync("POST", "/whole.bin", OptimisticPut(), new UnitTestCopyingRequestBody(TenBytesOfTus), CutPutAfter(6));

        Assert.AreEqual(405, answer.Status.Code);
        Assert.IsEmpty(tus.Book.Ids);
    }

    [TestMethod]
    public async Task AnswerAsync_DraftCreationWithoutTheOptIn_IsStoredAsAFileAsBefore()
    {
        var tus = new TusHarness(this) { OptedIn = false };

        var answer = await tus.SendAsync("PUT", "/new.bin", DraftCreation(), new UnitTestCopyingRequestBody([]));

        Assert.AreEqual(201, answer.Status.Code);
        Assert.IsNull(FieldOf(answer, "Location"));
    }

    [TestMethod]
    [DataRow("yes")]
    [DataRow("?2")]
    public async Task AnswerAsync_DraftCreationWithAnUploadCompleteThatIsNoBoolean_Is400(string value)
    {
        var tus = new TusHarness(this);

        var answer = await tus.SendAsync("PUT", "/new.bin", Draft(("Upload-Complete", value)));

        Assert.AreEqual(400, answer.Status.Code);
    }

    [TestMethod]
    public async Task AnswerAsync_CreationNamingBothTusAndTheDraft_Is400()
    {
        var tus = new TusHarness(this);

        var answer = await tus.SendAsync("POST", "/new.bin", Tus(("Upload-Complete", "?0"), ("Upload-Length", "5")));

        Assert.AreEqual(400, answer.Status.Code);
        Assert.IsEmpty(tus.Book.Ids);
    }

    [TestMethod]
    [DataRow("abc", "/new.bin", DisplayName = "A length that is no number")]
    [DataRow("5", "/folder/", DisplayName = "A path that names no file")]
    public async Task AnswerAsync_DraftCreationThatCannotBeUnderstood_Is400(string length, string path)
    {
        var tus = new TusHarness(this);

        var answer = await tus.SendAsync("PUT", path, DraftCreation(("Upload-Length", length)));

        Assert.AreEqual(400, answer.Status.Code);
    }

    [TestMethod]
    public async Task AnswerAsync_DraftCreationDeclaringALengthPastTheLimit_Is413()
    {
        var tus = new TusHarness(this) { Limits = ExchangeLimits.Default with { MaxUploadBytes = 5 } };

        var answer = await tus.SendAsync("PUT", "/new.bin", DraftCreation(("Upload-Length", "6")));

        Assert.AreEqual(413, answer.Status.Code);
        Assert.IsEmpty(tus.Book.Ids);
    }

    [TestMethod]
    public async Task AnswerAsync_DraftCreationWhoseBodyIsPastTheLimit_Is413()
    {
        var tus = new TusHarness(this) { Limits = ExchangeLimits.Default with { MaxUploadBytes = 3 } };

        var answer = await tus.SendAsync("PUT", "/new.bin", DraftCreation(), new UnitTestCopyingRequestBody(TenBytesOfTus[..4]));

        Assert.AreEqual(413, answer.Status.Code);
        Assert.IsEmpty(tus.Book.Ids);
    }

    [TestMethod]
    public async Task AnswerAsync_DraftCreationWhoseBodyIsExactlyTheLimit_StagesIt()
    {
        var tus = new TusHarness(this) { Limits = ExchangeLimits.Default with { MaxUploadBytes = 3 } };

        var answer = await tus.SendAsync("PUT", "/new.bin", DraftCreation(), new UnitTestCopyingRequestBody(TenBytesOfTus[..3]));

        Assert.AreEqual(201, answer.Status.Code);
        Assert.AreEqual("3", FieldOf(answer, "Upload-Offset"));
    }

    [TestMethod]
    public async Task AnswerAsync_DraftCreationAtADestinationThatCouldNeverBeWritten_IsRefusedAsAPutIsWithNoTusField()
    {
        var tus = new TusHarness(this);

        var answer = await tus.SendAsync("PUT", "/missing-folder/new.bin", DraftCreation());

        Assert.AreEqual(409, answer.Status.Code);
        Assert.IsNull(FieldOf(answer, "Tus-Resumable"));
        Assert.IsEmpty(tus.Book.Ids);
    }

    [TestMethod]
    public async Task AnswerAsync_DraftCreationWhoseBodyBreaks_IsRefusedAndMakesNoUpload()
    {
        var tus = new TusHarness(this);

        var answer = await tus.SendAsync("PUT", "/new.bin", DraftCreation(), new UnitTestCopyingRequestBody(TenBytesOfTus[..2], HttpRequestBodyDiscardOutcome.Incomplete));

        Assert.AreEqual(HttpStatus.BadRequest, answer.Status);
        Assert.IsEmpty(tus.Book.Ids);
    }

    [TestMethod]
    public async Task AnswerAsync_DraftCreationWhenSixtyFourUploadsAreInProgress_Is507()
    {
        var tus = new TusHarness(this);
        for (var number = 0; number < ResumableUploads.MaxUploads; number++)
        {
            tus.Book.Create($"id{number}", "/x.bin", 1, null, Now);
        }

        var answer = await tus.SendAsync("PUT", "/new.bin", DraftCreation());

        Assert.AreEqual(507, answer.Status.Code);
    }

    [TestMethod]
    public async Task AnswerAsync_DraftCreationWhoseBodyAlreadyReachesTheLengthItSaysIsNotComplete_Is400AndMakesNoUpload()
    {
        var tus = new TusHarness(this);

        var answer = await tus.SendAsync("PUT", "/new.bin", DraftCreation(("Upload-Length", "4")), new UnitTestCopyingRequestBody(TenBytesOfTus[..4]));

        Assert.AreEqual(400, answer.Status.Code);
        Assert.IsEmpty(tus.Book.Ids);
        Assert.AreEqual("cancelled", tus.UploadChanges.Last().Change);
    }

    [TestMethod]
    public async Task AnswerAsync_DraftCreationWhoseBodyHasNoRoomToStage_Is507AndMakesNoUpload()
    {
        var tus = new TusHarness(this) { StagedByteLimit = 3 };

        var answer = await tus.SendAsync("PUT", "/new.bin", DraftCreation(), new UnitTestCopyingRequestBody(TenBytesOfTus[..4]));

        Assert.AreEqual(507, answer.Status.Code);
        Assert.IsEmpty(tus.Book.Ids);
    }

    [TestMethod]
    public async Task AnswerAsync_DraftHeadOfAnUpload_ReportsOffsetCompletenessAndLength()
    {
        var tus = new TusHarness(this);
        await tus.SendAsync("PUT", "/new.bin", DraftCreation(("Upload-Length", "10")), new UnitTestCopyingRequestBody(TenBytesOfTus[..3]));
        tus.Clock = Now.AddSeconds(100);

        var head = await tus.SendAsync("HEAD", FirstUploadUrl);

        Assert.AreEqual(204, head.Status.Code);
        Assert.AreEqual("3", FieldOf(head, "Upload-Offset"));
        Assert.AreEqual("?0", FieldOf(head, "Upload-Complete"));
        Assert.AreEqual("10", FieldOf(head, "Upload-Length"));
        Assert.AreEqual("no-store", FieldOf(head, "Cache-Control"));
        Assert.AreEqual("min-size=0, max-size=104857600, expires=3500", FieldOf(head, "Upload-Limit"));
    }

    [TestMethod]
    public async Task AnswerAsync_DraftHeadOfAnUploadWithNoLength_SendsNoLength()
    {
        var tus = new TusHarness(this);
        await tus.SendAsync("PUT", "/new.bin", DraftCreation());

        var head = await tus.SendAsync("HEAD", FirstUploadUrl);

        Assert.IsNull(FieldOf(head, "Upload-Length"));
    }

    [TestMethod]
    [DataRow("Upload-Offset", "0")]
    [DataRow("Upload-Complete", "?0")]
    [DataRow("Upload-Length", "5")]
    public async Task AnswerAsync_DraftHeadCarryingAnUploadField_Is400(string name, string value)
    {
        var tus = new TusHarness(this);
        await tus.SendAsync("PUT", "/new.bin", DraftCreation());

        var head = await tus.SendAsync("HEAD", FirstUploadUrl, Draft((name, value)));

        Assert.AreEqual(400, head.Status.Code);
    }

    [TestMethod]
    public async Task AnswerAsync_DraftRequestsToAnUnknownUpload_Are404()
    {
        var tus = new TusHarness(this);

        Assert.AreEqual(404, (await tus.SendAsync("HEAD", FirstUploadUrl)).Status.Code);
        Assert.AreEqual(404, (await tus.SendAsync("DELETE", FirstUploadUrl)).Status.Code);
        Assert.AreEqual(404, (await DraftPatchAsync(tus, FirstUploadUrl, "0", "?0", [])).Status.Code);
    }

    [TestMethod]
    public async Task AnswerAsync_DraftRequestToADraftUploadNamingTus_Is400()
    {
        var tus = new TusHarness(this);
        await tus.SendAsync("PUT", "/new.bin", DraftCreation());

        var head = await tus.SendAsync("HEAD", FirstUploadUrl, Tus());

        Assert.AreEqual(400, head.Status.Code);
        Assert.AreEqual("1.0.0", FieldOf(head, "Tus-Resumable"));
    }

    [TestMethod]
    public async Task AnswerAsync_DraftPatchesToTheLength_AppendThenStoreTheFileOnComplete()
    {
        var tus = new TusHarness(this);
        await tus.SendAsync("PUT", "/new.bin", DraftCreation(("Upload-Length", "10")));

        var first = await DraftPatchAsync(tus, FirstUploadUrl, "0", "?0", TenBytesOfTus[..4]);
        var head = await tus.SendAsync("HEAD", FirstUploadUrl);
        var second = await DraftPatchAsync(tus, FirstUploadUrl, "4", "?1", TenBytesOfTus[4..]);
        var after = await tus.SendAsync("HEAD", FirstUploadUrl);

        Assert.AreEqual(201, first.Status.Code);
        Assert.AreEqual("4", FieldOf(first, "Upload-Offset"));
        Assert.AreEqual("?0", FieldOf(first, "Upload-Complete"));
        Assert.AreEqual("4", FieldOf(head, "Upload-Offset"));
        Assert.AreEqual(201, second.Status.Code);
        Assert.AreEqual("10", FieldOf(second, "Upload-Offset"));
        Assert.AreEqual("?1", FieldOf(second, "Upload-Complete"));
        Assert.AreEqual(404, after.Status.Code);
        CollectionAssert.AreEqual(TenBytesOfTus, ReadStored(tus.FileSystem, "new.bin"));
        CollectionAssert.AreEqual(
            new[] { ("created", FirstUploadUrl, 0L), ("appended", FirstUploadUrl, 4L), ("appended", FirstUploadUrl, 6L), ("completed", FirstUploadUrl, 10L) },
            tus.UploadChanges.Select(change => (change.Change, change.Name, change.ByteCount!.Value)).ToArray());
    }

    [TestMethod]
    public async Task AnswerAsync_DraftUploadOfUnknownLength_IsFinishedByUploadCompleteAlone()
    {
        var tus = new TusHarness(this);
        await tus.SendAsync("PUT", "/new.bin", DraftCreation());

        var done = await DraftPatchAsync(tus, FirstUploadUrl, "0", "?1", TenBytesOfTus);

        Assert.AreEqual(201, done.Status.Code);
        CollectionAssert.AreEqual(TenBytesOfTus, ReadStored(tus.FileSystem, "new.bin"));
    }

    [TestMethod]
    public async Task AnswerAsync_DraftPatchAtTheWrongOffset_Is409WithTheRealOffsetAndTheMismatchProblem()
    {
        var tus = new TusHarness(this);
        await tus.SendAsync("PUT", "/new.bin", DraftCreation(("Upload-Length", "10")), new UnitTestCopyingRequestBody(TenBytesOfTus[..4]));

        var answer = await DraftPatchAsync(tus, FirstUploadUrl, "2", "?0", TenBytesOfTus[2..4]);

        Assert.AreEqual(409, answer.Status.Code);
        Assert.AreEqual("4", FieldOf(answer, "Upload-Offset"));
        Assert.AreEqual("application/problem+json", FieldOf(answer, "Content-Type"));
        var problem = System.Text.Encoding.ASCII.GetString(((HttpAnswerBody.Bytes)answer.Body).Content.Span);
        Assert.AreEqual(answer.Fields.Single(field => field.Key == "Content-Length").Value, problem.Length.ToString(CultureInfo.InvariantCulture));
        StringAssert.Contains(problem, "\"type\":\"https://iana.org/assignments/http-problem-types#mismatching-upload-offset\"");
        StringAssert.Contains(problem, "\"expected-offset\":4,\"provided-offset\":2");
    }

    [TestMethod]
    public async Task AnswerAsync_DraftPatchOfAnotherMediaType_Is415()
    {
        var tus = new TusHarness(this);
        await tus.SendAsync("PUT", "/new.bin", DraftCreation());

        var answer = await DraftPatchAsync(tus, FirstUploadUrl, "0", "?0", [], contentType: "text/plain");

        Assert.AreEqual(415, answer.Status.Code);
    }

    [TestMethod]
    [DataRow("x", "?0", true, DisplayName = "An offset that is no number")]
    [DataRow("0", "maybe", true, DisplayName = "A completeness that is no boolean")]
    [DataRow("0", "?0", false, DisplayName = "A body that cannot be read")]
    public async Task AnswerAsync_DraftPatchThatCannotBeUnderstood_Is400(string offset, string complete, bool readable)
    {
        var tus = new TusHarness(this);
        await tus.SendAsync("PUT", "/new.bin", DraftCreation());

        var answer = await tus.SendAsync("PATCH", FirstUploadUrl, Draft(("Content-Type", PartialUpload), ("Upload-Offset", offset), ("Upload-Complete", complete)), new UnitTestCopyingRequestBody([], isReadable: readable));

        Assert.AreEqual(400, answer.Status.Code);
    }

    [TestMethod]
    public async Task AnswerAsync_DraftPatchWithABodyPastTheLength_Is400AndKeepsItsOffset()
    {
        var tus = new TusHarness(this);
        await tus.SendAsync("PUT", "/new.bin", DraftCreation(("Upload-Length", "4")));

        var answer = await DraftPatchAsync(tus, FirstUploadUrl, "0", "?0", TenBytesOfTus[..6]);

        Assert.AreEqual(400, answer.Status.Code);
        Assert.AreEqual("0", FieldOf(await tus.SendAsync("HEAD", FirstUploadUrl), "Upload-Offset"));
    }

    [TestMethod]
    [DataRow("?1", 3, DisplayName = "Complete short of the length")]
    [DataRow("?0", 4, DisplayName = "Not complete at the length")]
    public async Task AnswerAsync_DraftPatchWhoseCompletenessDisagreesWithTheLength_Is400AndChangesNothing(string complete, int count)
    {
        var tus = new TusHarness(this);
        await tus.SendAsync("PUT", "/new.bin", DraftCreation(("Upload-Length", "4")));

        var answer = await DraftPatchAsync(tus, FirstUploadUrl, "0", complete, TenBytesOfTus[..count]);

        Assert.AreEqual(400, answer.Status.Code);
        Assert.AreEqual("0", FieldOf(await tus.SendAsync("HEAD", FirstUploadUrl), "Upload-Offset"));
    }

    [TestMethod]
    public async Task AnswerAsync_DraftPatchWithNoRoomToStage_Is507()
    {
        var tus = new TusHarness(this) { StagedByteLimit = 3 };
        await tus.SendAsync("PUT", "/new.bin", DraftCreation());

        var answer = await DraftPatchAsync(tus, FirstUploadUrl, "0", "?0", TenBytesOfTus[..3]);
        var past = await DraftPatchAsync(tus, FirstUploadUrl, "3", "?0", TenBytesOfTus[..1]);

        Assert.AreEqual(201, answer.Status.Code);
        Assert.AreEqual(507, past.Status.Code);
    }

    [TestMethod]
    public async Task AnswerAsync_DraftPatchGoingPastTheMaxFileSize_Is413()
    {
        var tus = new TusHarness(this) { Limits = ExchangeLimits.Default with { MaxUploadBytes = 5 } };
        await tus.SendAsync("PUT", "/new.bin", DraftCreation());

        var within = await DraftPatchAsync(tus, FirstUploadUrl, "0", "?0", TenBytesOfTus[..3]);
        var past = await DraftPatchAsync(tus, FirstUploadUrl, "3", "?0", TenBytesOfTus[..3]);

        Assert.AreEqual(201, within.Status.Code);
        Assert.AreEqual(413, past.Status.Code);
        Assert.AreEqual("3", FieldOf(await tus.SendAsync("HEAD", FirstUploadUrl), "Upload-Offset"));
    }

    [TestMethod]
    public async Task AnswerAsync_DraftPatchReachingExactlyTheMaxFileSize_CompletesTheUpload()
    {
        var tus = new TusHarness(this) { Limits = ExchangeLimits.Default with { MaxUploadBytes = 5 } };
        await tus.SendAsync("PUT", "/new.bin", DraftCreation());
        await DraftPatchAsync(tus, FirstUploadUrl, "0", "?0", TenBytesOfTus[..3]);

        var answer = await DraftPatchAsync(tus, FirstUploadUrl, "3", "?1", TenBytesOfTus[3..5]);

        Assert.AreEqual(201, answer.Status.Code);
        CollectionAssert.AreEqual(TenBytesOfTus[..5], ReadStored(tus.FileSystem, "new.bin"));
    }

    [TestMethod]
    public async Task AnswerAsync_DraftPatchWhoseBodyGoesPastTheUploadLimit_IsRefused()
    {
        var tus = new TusHarness(this);
        await tus.SendAsync("PUT", "/new.bin", DraftCreation());

        var answer = await DraftPatchAsync(tus, FirstUploadUrl, "0", "?0", TenBytesOfTus[..2], HttpRequestBodyDiscardOutcome.TooLarge);

        Assert.AreEqual(413, answer.Status.Code);
        Assert.AreEqual("0", FieldOf(await tus.SendAsync("HEAD", FirstUploadUrl), "Upload-Offset"));
    }

    [TestMethod]
    public async Task AnswerAsync_DraftPatchWhoseBodyBreaksPartWay_KeepsTheBytesThatArrivedAndIsRefused()
    {
        var tus = new TusHarness(this);
        await tus.SendAsync("PUT", "/new.bin", DraftCreation(("Upload-Length", "10")));

        var answer = await DraftPatchAsync(tus, FirstUploadUrl, "0", "?0", TenBytesOfTus[..5], HttpRequestBodyDiscardOutcome.Incomplete);
        var head = await tus.SendAsync("HEAD", FirstUploadUrl);

        Assert.AreEqual(HttpStatus.BadRequest, answer.Status);
        Assert.AreEqual("5", FieldOf(head, "Upload-Offset"));
    }

    [TestMethod]
    public async Task AnswerAsync_DraftUploadTheStoreRefusesAtCompletion_IsAnsweredAsAPutIsAndTheUploadIsGone()
    {
        var tus = new TusHarness(this) { StoreMaxUploadBytes = 8 };
        await tus.SendAsync("PUT", "/new.bin", DraftCreation());

        var answer = await DraftPatchAsync(tus, FirstUploadUrl, "0", "?1", TenBytesOfTus);

        Assert.AreEqual(413, answer.Status.Code);
        Assert.IsNull(FieldOf(answer, "Tus-Resumable"));
        Assert.AreEqual(404, (await tus.SendAsync("HEAD", FirstUploadUrl)).Status.Code);
        Assert.AreEqual("cancelled", tus.UploadChanges.Last().Change);
    }

    [TestMethod]
    public async Task AnswerAsync_DraftPatchWhoseUploadVanishesWhileItsBodyArrives_Is404()
    {
        var tus = new TusHarness(this);
        await tus.SendAsync("PUT", "/new.bin", DraftCreation());

        var answer = await tus.SendAsync("PATCH", FirstUploadUrl, Draft(("Content-Type", PartialUpload), ("Upload-Offset", "0"), ("Upload-Complete", "?0")), new UnitTestCopyingRequestBody(TenBytesOfTus, beforeCopy: () => tus.Book.Remove(FirstUploadUrl[ResumableUploadState.UrlPrefix.Length..])));

        Assert.AreEqual(404, answer.Status.Code);
    }

    [TestMethod]
    public async Task AnswerAsync_DraftPatchWithNoBodyAnnounced_AppendsNothingAndAnswersTheOffset()
    {
        var tus = new TusHarness(this);
        await tus.SendAsync("PUT", "/new.bin", DraftCreation());

        var answer = await tus.SendAsync("PATCH", FirstUploadUrl, Draft(("Content-Type", PartialUpload), ("Upload-Offset", "0"), ("Upload-Complete", "?0")), new UnitTestCopyingRequestBody([], isAnnounced: false));

        Assert.AreEqual(201, answer.Status.Code);
        Assert.AreEqual("0", FieldOf(answer, "Upload-Offset"));
    }

    [TestMethod]
    public async Task AnswerAsync_DraftPatchWithNoMediaType_Is415()
    {
        var tus = new TusHarness(this);
        await tus.SendAsync("PUT", "/new.bin", DraftCreation());

        var answer = await tus.SendAsync("PATCH", FirstUploadUrl, Draft(("Upload-Offset", "0"), ("Upload-Complete", "?0")), new UnitTestCopyingRequestBody([]));

        Assert.AreEqual(415, answer.Status.Code);
    }

    [TestMethod]
    public async Task AnswerAsync_DraftPatchWithNoMaxFileSize_CompletesTheUpload()
    {
        var tus = new TusHarness(this) { Limits = ExchangeLimits.Default with { MaxUploadBytes = 0 } };
        await tus.SendAsync("PUT", "/new.bin", DraftCreation());

        var answer = await DraftPatchAsync(tus, FirstUploadUrl, "0", "?1", TenBytesOfTus);

        Assert.AreEqual(201, answer.Status.Code);
    }

    [TestMethod]
    public async Task AnswerAsync_PatchOfAServedPathCarryingUploadComplete_IsStillRefusedAsBefore()
    {
        var tus = new TusHarness(this);

        var answer = await tus.SendAsync("PATCH", "/new.bin", Draft(("Upload-Complete", "?0")));

        Assert.AreEqual(405, answer.Status.Code);
    }

    [TestMethod]
    public async Task AnswerAsync_DraftDelete_CancelsTheUploadAndFreesIt()
    {
        var tus = new TusHarness(this);
        await tus.SendAsync("PUT", "/new.bin", DraftCreation());

        var cancelled = await tus.SendAsync("DELETE", FirstUploadUrl);

        Assert.AreEqual(204, cancelled.Status.Code);
        Assert.AreEqual(404, (await tus.SendAsync("HEAD", FirstUploadUrl)).Status.Code);
        Assert.AreEqual(("cancelled", FirstUploadUrl, (long?)null), tus.UploadChanges.Last());
    }

    [TestMethod]
    [DataRow("Upload-Offset", "0")]
    [DataRow("Upload-Complete", "?0")]
    public async Task AnswerAsync_DraftDeleteCarryingAnUploadField_Is400AndKeepsTheUpload(string name, string value)
    {
        var tus = new TusHarness(this);
        await tus.SendAsync("PUT", "/new.bin", DraftCreation());

        var answer = await tus.SendAsync("DELETE", FirstUploadUrl, Draft((name, value)));

        Assert.AreEqual(400, answer.Status.Code);
        Assert.AreEqual(204, (await tus.SendAsync("HEAD", FirstUploadUrl)).Status.Code);
    }

    [TestMethod]
    public async Task AnswerAsync_DraftUploadLeftAlone_ExpiresAndIsGone()
    {
        var tus = new TusHarness(this);
        await tus.SendAsync("PUT", "/new.bin", DraftCreation());
        tus.Clock = Now.AddHours(2);

        Assert.AreEqual(404, (await tus.SendAsync("HEAD", FirstUploadUrl)).Status.Code);
    }

    [TestMethod]
    public async Task AnswerAsync_OptionsWithResumableUploads_AdvertisesTheUploadLimitOfTheDraft()
    {
        var tus = new TusHarness(this);
        var unlimited = new TusHarness(this) { Limits = ExchangeLimits.Default with { MaxUploadBytes = 0 } };

        var limited = await tus.SendAsync("OPTIONS", "/anything");
        var free = await unlimited.SendAsync("OPTIONS", "/anything");

        Assert.AreEqual("min-size=0, max-size=104857600, expires=3600", FieldOf(limited, "Upload-Limit"));
        Assert.AreEqual("min-size=0, expires=3600", FieldOf(free, "Upload-Limit"));
    }

    [TestMethod]
    public async Task AnswerAsync_DraftUploadWhoseTusRequestComesWithoutAVersion_IsStill412ForATusUpload()
    {
        var tus = new TusHarness(this);
        await tus.SendAsync("POST", "/new.bin", Tus(("Upload-Length", "10")));

        var answer = await DraftPatchAsync(tus, FirstUploadUrl, "0", "?0", []);

        Assert.AreEqual(412, answer.Status.Code);
    }

    [TestMethod]
    public async Task ServeAsync_Http11DraftCreation_WritesThe104BeforeThe201()
    {
        var store = new ContentStore(UploadRoot, new InMemoryContentFileSystem(new FixedTimeProvider(Now)), new ContentExposureOptions { AllowUploads = true });
        var server = new HttpProtocolServer(store, new AnonymousAuthenticationPolicy()) { ResumableUploads = new ResumableUploads(ResumableUploads.DefaultLifetime) };
        var connection = new InMemoryConnection([Ascii("PUT /new.bin HTTP/1.1\r\nHost: x\r\nUpload-Complete: ?0\r\nUpload-Draft-Interop-Version: 6\r\nContent-Length: 0\r\nConnection: close\r\n\r\n")]);

        await server.ServeAsync(connection, Context(new RecordingExchangeLog(), new ManualTimeProvider(Now), TestContext.CancellationToken));

        var written = Latin1(connection.WrittenBytes);
        StringAssert.StartsWith(written, "HTTP/1.1 104 Upload Resumption Supported\r\n");
        StringAssert.Contains(written, "Upload-Draft-Interop-Version: 6\r\n");
        StringAssert.Contains(written, "\r\n\r\nHTTP/1.1 201 Created\r\n");
        StringAssert.Contains(written, "Upload-Complete: ?0\r\n");
    }

    [TestMethod]
    public async Task ServeStreamAsync_Http2DraftCreation_WritesThe104BeforeThe201()
    {
        var head = new Http2RequestHead("PUT", "/new.bin", "127.0.0.1:18050", [new("upload-complete", "?0"), new("upload-draft-interop-version", "6")], null, false);
        var test = new Http2TestStream(head, isBodyAnnounced: false, TestContext.CancellationToken);
        var store = new ContentStore(UploadRoot, new InMemoryContentFileSystem(new FixedTimeProvider(Now)), new ContentExposureOptions { AllowUploads = true });
        var context = Context(new RecordingExchangeLog(), new ManualTimeProvider(Now), TestContext.CancellationToken);
        var answerer = new HttpRequestAnswerer(context, store, new AnonymousAuthenticationPolicy().StartHttpConnection(null), resumableUploads: new ResumableUploads(ResumableUploads.DefaultLifetime));

        await new Http2StreamAnswerWriter(answerer, context).ServeStreamAsync(test.Stream, TestContext.CancellationToken);

        var response = Http2TestClient.Responses(test.Connection.WrittenBytes)[1];
        Assert.HasCount(2, response.HeaderBlocks);
        Assert.AreEqual("104", response.HeaderBlocks[0][0].Value);
        Assert.IsTrue(response.HeaderBlocks[0].Any(field => field.Name == "location" && field.Value.StartsWith("/.surl-uploads/", StringComparison.Ordinal)));
        Assert.AreEqual("201", response.Status);
        Assert.IsTrue(response.Fields.Any(field => field.Name == "upload-complete" && field.Value == "?0"));
    }
}
