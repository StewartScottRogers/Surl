using System.Globalization;
using System.Security.Cryptography;
using Surl.Content;
using Surl.HttpMessage;
using Surl.Protocol.Abstractions;
using static Surl.Protocol.Http.HttpServerHarness;

namespace Surl.Protocol.Http;

/// <summary>
/// The tus extensions creation-with-upload, creation-defer-length, checksum and concatenation (ADR-0221 decision 13, BL-2815).
/// Request bytes are written from https://tus.io/protocols/resumable-upload, the extension sections of the same names.
/// </summary>
public sealed partial class HttpRequestAnswererTests
{
    private const string SecondUploadUrl = "/.surl-uploads/02020202020202020202020202020202";

    private static string Sha1Of(byte[] bytes) => "sha1 " + Convert.ToBase64String(SHA1.HashData(bytes));

    private static KeyValuePair<string, string>[] OffsetPatch(long offset, params (string Name, string Value)[] more) =>
        Tus([("Content-Type", OffsetStream), ("Upload-Offset", offset.ToString(CultureInfo.InvariantCulture)), .. more]);

    private static UnitTestCopyingRequestBody Body(byte[] bytes) => new(bytes);

    [TestMethod]
    public async Task AnswerAsync_CreationWithUpload_StoresTheBodyAndAnswersTheOffset()
    {
        var tus = new TusHarness(this);

        var created = await tus.SendAsync("POST", "/new.bin", Tus(("Upload-Length", "10"), ("Content-Type", OffsetStream)), Body(TenBytesOfTus));

        Assert.AreEqual(201, created.Status.Code);
        Assert.AreEqual(FirstUploadUrl, FieldOf(created, "Location"));
        Assert.AreEqual("10", FieldOf(created, "Upload-Offset"));
        CollectionAssert.AreEqual(TenBytesOfTus, ReadStored(tus.FileSystem, "new.bin"));
        CollectionAssert.AreEqual(new[] { "created", "appended", "completed" }, tus.UploadChanges.Select(change => change.Change).ToArray());
    }

    [TestMethod]
    public async Task AnswerAsync_CreationWithUploadOfPartOfTheFile_KeepsTheBytesForAPatch()
    {
        var tus = new TusHarness(this);

        var created = await tus.SendAsync("POST", "/new.bin", Tus(("Upload-Length", "10"), ("Content-Type", OffsetStream)), Body(TenBytesOfTus[..4]));
        var patched = await tus.PatchAsync(FirstUploadUrl, 4, TenBytesOfTus[4..]);

        Assert.AreEqual("4", FieldOf(created, "Upload-Offset"));
        Assert.AreEqual(204, patched.Status.Code);
        CollectionAssert.AreEqual(TenBytesOfTus, ReadStored(tus.FileSystem, "new.bin"));
    }

    [TestMethod]
    public async Task AnswerAsync_CreationWithUploadPastItsLength_Is413AndLeavesNoUpload()
    {
        var tus = new TusHarness(this);

        var created = await tus.SendAsync("POST", "/new.bin", Tus(("Upload-Length", "4"), ("Content-Type", OffsetStream)), Body(TenBytesOfTus));

        Assert.AreEqual(413, created.Status.Code);
        Assert.AreEqual(404, (await tus.SendAsync("HEAD", FirstUploadUrl, Tus())).Status.Code);
        CollectionAssert.AreEqual(new[] { "created", "cancelled" }, tus.UploadChanges.Select(change => change.Change).ToArray());
    }

    [TestMethod]
    public async Task AnswerAsync_CreationWithUploadTheStoreRefusesAsOutOfSpace_Is507AndTheUploadIsGone()
    {
        var faults = new ScriptedFaultPlan(new FaultRule("f1", FaultKind.OutOfSpace) { Listener = "http://127.0.0.1:18050/" });
        var tus = new TusHarness(this) { StoreFaults = faults };

        var created = await tus.SendAsync("POST", "/new.bin", Tus(("Upload-Length", "4"), ("Content-Type", OffsetStream)), Body(TenBytesOfTus[..4]));

        Assert.AreEqual(507, created.Status.Code);
        Assert.AreEqual(404, (await tus.SendAsync("HEAD", FirstUploadUrl, Tus())).Status.Code);
    }

    [TestMethod]
    public async Task AnswerAsync_CreationWithABodyAndAZeroLengthOrAFinalConcat_Is400()
    {
        var tus = new TusHarness(this);

        var zero = await tus.SendAsync("POST", "/new.bin", Tus(("Upload-Length", "0"), ("Content-Type", OffsetStream)), Body(TenBytesOfTus));
        var final = await tus.SendAsync("POST", "/new.bin", Tus(("Upload-Concat", "final;" + FirstUploadUrl), ("Content-Type", OffsetStream)), Body(TenBytesOfTus));

        Assert.AreEqual(400, zero.Status.Code);
        Assert.AreEqual(400, final.Status.Code);
    }

    [TestMethod]
    public async Task AnswerAsync_CreationWithDeferredLength_IsHeadedWithoutALengthUntilAPatchSetsIt()
    {
        var tus = new TusHarness(this);

        var created = await tus.SendAsync("POST", "/new.bin", Tus(("Upload-Defer-Length", "1")));
        var head = await tus.SendAsync("HEAD", FirstUploadUrl, Tus());
        var first = await tus.SendAsync("PATCH", FirstUploadUrl, OffsetPatch(0, ("Upload-Length", "10")), Body(TenBytesOfTus[..4]));
        var headAfter = await tus.SendAsync("HEAD", FirstUploadUrl, Tus());
        var second = await tus.PatchAsync(FirstUploadUrl, 4, TenBytesOfTus[4..]);

        Assert.AreEqual(201, created.Status.Code);
        Assert.AreEqual("1", FieldOf(head, "Upload-Defer-Length"));
        Assert.IsNull(FieldOf(head, "Upload-Length"));
        Assert.AreEqual(204, first.Status.Code);
        Assert.AreEqual("10", FieldOf(headAfter, "Upload-Length"));
        Assert.IsNull(FieldOf(headAfter, "Upload-Defer-Length"));
        Assert.AreEqual(204, second.Status.Code);
        CollectionAssert.AreEqual(TenBytesOfTus, ReadStored(tus.FileSystem, "new.bin"));
    }

    [TestMethod]
    public async Task AnswerAsync_PatchThatSetsTheWholeLengthAtOnce_StoresTheFile()
    {
        var tus = new TusHarness(this);
        await tus.SendAsync("POST", "/new.bin", Tus(("Upload-Defer-Length", "1")));

        var patched = await tus.SendAsync("PATCH", FirstUploadUrl, OffsetPatch(0, ("Upload-Length", "10")), Body(TenBytesOfTus));

        Assert.AreEqual(204, patched.Status.Code);
        CollectionAssert.AreEqual(TenBytesOfTus, ReadStored(tus.FileSystem, "new.bin"));
    }

    [TestMethod]
    public async Task AnswerAsync_PatchRepeatingTheLengthAlreadySet_IsAccepted()
    {
        var tus = new TusHarness(this);
        await tus.SendAsync("POST", "/new.bin", Tus(("Upload-Length", "10")));

        var patched = await tus.SendAsync("PATCH", FirstUploadUrl, OffsetPatch(0, ("Upload-Length", "10")), Body(TenBytesOfTus[..4]));

        Assert.AreEqual(204, patched.Status.Code);
    }

    [TestMethod]
    public async Task AnswerAsync_PatchSettingALengthThatCannotBe_IsRefused()
    {
        var tus = new TusHarness(this) { Limits = ExchangeLimits.Default with { MaxUploadBytes = 100 } };
        await tus.SendAsync("POST", "/fixed.bin", Tus(("Upload-Length", "10")));
        await tus.SendAsync("POST", "/deferred.bin", Tus(("Upload-Defer-Length", "1")));
        await tus.SendAsync("PATCH", SecondUploadUrl, OffsetPatch(0), Body(TenBytesOfTus[..5]));

        var changed = await tus.SendAsync("PATCH", FirstUploadUrl, OffsetPatch(0, ("Upload-Length", "7")), Body(TenBytesOfTus[..2]));
        var belowOffset = await tus.SendAsync("PATCH", SecondUploadUrl, OffsetPatch(5, ("Upload-Length", "3")), Body(TenBytesOfTus[..1]));
        var notANumber = await tus.SendAsync("PATCH", SecondUploadUrl, OffsetPatch(5, ("Upload-Length", "x")), Body(TenBytesOfTus[..1]));
        var tooBig = await tus.SendAsync("PATCH", SecondUploadUrl, OffsetPatch(5, ("Upload-Length", "101")), Body(TenBytesOfTus[..1]));

        Assert.AreEqual(400, changed.Status.Code);
        Assert.AreEqual(400, belowOffset.Status.Code);
        Assert.AreEqual(400, notANumber.Status.Code);
        Assert.AreEqual(413, tooBig.Status.Code);
        Assert.AreEqual("100", FieldOf(tooBig, "Tus-Max-Size"));
    }

    [TestMethod]
    [DataRow("0", null)]
    [DataRow("2", null)]
    [DataRow("1", "5")]
    public async Task AnswerAsync_CreationWithABadDeferLength_Is400(string defer, string? length)
    {
        var tus = new TusHarness(this);
        var fields = length is null ? Tus(("Upload-Defer-Length", defer)) : Tus(("Upload-Defer-Length", defer), ("Upload-Length", length));

        var answer = await tus.SendAsync("POST", "/new.bin", fields);

        Assert.AreEqual(400, answer.Status.Code);
    }

    [TestMethod]
    public async Task AnswerAsync_PatchWithAMatchingChecksum_AppendsTheBytes()
    {
        var tus = new TusHarness(this);
        await tus.SendAsync("POST", "/new.bin", Tus(("Upload-Length", "10")));

        var patched = await tus.SendAsync("PATCH", FirstUploadUrl, OffsetPatch(0, ("Upload-Checksum", Sha1Of(TenBytesOfTus[..4]))), Body(TenBytesOfTus[..4]));

        Assert.AreEqual(204, patched.Status.Code);
        Assert.AreEqual("4", FieldOf(patched, "Upload-Offset"));
    }

    [TestMethod]
    public async Task AnswerAsync_PatchWithAChecksumThatDoesNotMatch_Is460AndDiscardsTheChunk()
    {
        var tus = new TusHarness(this);
        await tus.SendAsync("POST", "/new.bin", Tus(("Upload-Length", "10")));

        var patched = await tus.SendAsync("PATCH", FirstUploadUrl, OffsetPatch(0, ("Upload-Checksum", Sha1Of(TenBytesOfTus[..3]))), Body(TenBytesOfTus[..4]));
        var head = await tus.SendAsync("HEAD", FirstUploadUrl, Tus());

        Assert.AreEqual(460, patched.Status.Code);
        Assert.AreEqual("0", FieldOf(head, "Upload-Offset"));
    }

    [TestMethod]
    [DataRow("md5 1B2M2Y8AsgTpgAmY7PhCfg==")]
    [DataRow("sha1")]
    [DataRow("sha1 not base64!")]
    [DataRow("sha1 YWJj")]
    [DataRow("sha1 a b")]
    public async Task AnswerAsync_PatchWithAnUnsupportedOrMalformedChecksum_Is400(string checksum)
    {
        var tus = new TusHarness(this);
        await tus.SendAsync("POST", "/new.bin", Tus(("Upload-Length", "10")));

        var patched = await tus.SendAsync("PATCH", FirstUploadUrl, OffsetPatch(0, ("Upload-Checksum", checksum)), Body(TenBytesOfTus[..4]));

        Assert.AreEqual(400, patched.Status.Code);
    }

    [TestMethod]
    public async Task AnswerAsync_ConcatenationOfPartialUploads_StoresOneFileAndDropsThePartialUploads()
    {
        var tus = new TusHarness(this);
        var first = await tus.SendAsync("POST", "/files/", Tus(("Upload-Length", "4"), ("Upload-Concat", "partial")));
        await tus.SendAsync("POST", "/files/", Tus(("Upload-Defer-Length", "1"), ("Upload-Concat", "partial")));
        await tus.PatchAsync(FirstUploadUrl, 0, TenBytesOfTus[..4]);
        await tus.SendAsync("PATCH", SecondUploadUrl, OffsetPatch(0, ("Upload-Length", "6")), Body(TenBytesOfTus[4..]));
        var partialHead = await tus.SendAsync("HEAD", FirstUploadUrl, Tus());

        var final = await tus.SendAsync("POST", "/joined.bin", Tus(("Upload-Concat", $"final;{FirstUploadUrl} http://example.test{SecondUploadUrl} {FirstUploadUrl}")));

        Assert.AreEqual(201, first.Status.Code);
        Assert.AreEqual("partial", FieldOf(partialHead, "Upload-Concat"));
        Assert.AreEqual("4", FieldOf(partialHead, "Upload-Offset"));
        Assert.AreEqual(201, final.Status.Code);
        CollectionAssert.AreEqual(TenBytesOfTus[..4].Concat(TenBytesOfTus[4..]).Concat(TenBytesOfTus[..4]).ToArray(), ReadStored(tus.FileSystem, "joined.bin"));
        Assert.AreEqual(404, (await tus.SendAsync("HEAD", FirstUploadUrl, Tus())).Status.Code);
        Assert.AreEqual(404, (await tus.SendAsync("HEAD", SecondUploadUrl, Tus())).Status.Code);
        Assert.AreEqual(1, tus.UploadChanges.Count(change => change.Change == "concatenated" && change.Name == FirstUploadUrl));
        Assert.AreEqual(1, tus.UploadChanges.Count(change => change.Change == "completed"));
    }

    [TestMethod]
    public async Task AnswerAsync_PartialUploadsOfZeroLength_AreJoinedToo()
    {
        var tus = new TusHarness(this);
        await tus.SendAsync("POST", "/part", Tus(("Upload-Length", "0"), ("Upload-Concat", "partial")));

        var final = await tus.SendAsync("POST", "/empty.bin", Tus(("Upload-Concat", $"final;{FirstUploadUrl}")));

        Assert.AreEqual(201, final.Status.Code);
        Assert.IsEmpty(ReadStored(tus.FileSystem, "empty.bin"));
    }

    [TestMethod]
    public async Task AnswerAsync_ConcatenationCannotJoinWhatIsMissingWholeOrNotPartial_Is400()
    {
        var tus = new TusHarness(this);
        await tus.SendAsync("POST", "/part", Tus(("Upload-Length", "4"), ("Upload-Concat", "partial")));
        await tus.SendAsync("POST", "/plain", Tus(("Upload-Length", "4")));

        var incomplete = await tus.SendAsync("POST", "/a.bin", Tus(("Upload-Concat", $"final;{FirstUploadUrl}")));
        var notPartial = await tus.SendAsync("POST", "/b.bin", Tus(("Upload-Concat", $"final;{SecondUploadUrl}")));
        var missing = await tus.SendAsync("POST", "/c.bin", Tus(("Upload-Concat", "final;/.surl-uploads/nothing")));

        Assert.AreEqual(400, incomplete.Status.Code);
        Assert.AreEqual(400, notPartial.Status.Code);
        Assert.AreEqual(400, missing.Status.Code);
    }

    [TestMethod]
    [DataRow("bogus")]
    [DataRow("final;")]
    [DataRow("final;/other/path")]
    [DataRow("final;/.surl-uploads/")]
    [DataRow("final;not-a-url")]
    [DataRow("final;http://example.test/other")]
    public async Task AnswerAsync_CreationWithABadUploadConcat_Is400(string concat)
    {
        var tus = new TusHarness(this);

        var answer = await tus.SendAsync("POST", "/new.bin", Tus(("Upload-Concat", concat)));

        Assert.AreEqual(400, answer.Status.Code);
    }

    [TestMethod]
    public async Task AnswerAsync_FinalUploadWithALength_Is400()
    {
        var tus = new TusHarness(this);

        var withLength = await tus.SendAsync("POST", "/new.bin", Tus(("Upload-Length", "4"), ("Upload-Concat", $"final;{FirstUploadUrl}")));
        var withDefer = await tus.SendAsync("POST", "/new.bin", Tus(("Upload-Defer-Length", "1"), ("Upload-Concat", $"final;{FirstUploadUrl}")));

        Assert.AreEqual(400, withLength.Status.Code);
        Assert.AreEqual(400, withDefer.Status.Code);
    }

    [TestMethod]
    public async Task AnswerAsync_FinalUploadPastTheUploadLimit_Is413AndKeepsThePartialUploads()
    {
        var tus = new TusHarness(this) { Limits = ExchangeLimits.Default with { MaxUploadBytes = 6 } };
        await tus.SendAsync("POST", "/part", Tus(("Upload-Length", "4"), ("Upload-Concat", "partial"), ("Content-Type", OffsetStream)), Body(TenBytesOfTus[..4]));

        var final = await tus.SendAsync("POST", "/new.bin", Tus(("Upload-Concat", $"final;{FirstUploadUrl} {FirstUploadUrl}")));

        Assert.AreEqual(413, final.Status.Code);
        Assert.AreEqual("6", FieldOf(final, "Tus-Max-Size"));
        Assert.AreEqual(200, (await tus.SendAsync("HEAD", FirstUploadUrl, Tus())).Status.Code);
    }

    [TestMethod]
    public async Task AnswerAsync_FinalUploadOfExactlyTheUploadLimit_IsStored()
    {
        var tus = new TusHarness(this) { Limits = ExchangeLimits.Default with { MaxUploadBytes = 8 } };
        await tus.SendAsync("POST", "/part", Tus(("Upload-Length", "4"), ("Upload-Concat", "partial"), ("Content-Type", OffsetStream)), Body(TenBytesOfTus[..4]));

        var final = await tus.SendAsync("POST", "/new.bin", Tus(("Upload-Concat", $"final;{FirstUploadUrl} {FirstUploadUrl}")));

        Assert.AreEqual(201, final.Status.Code);
        CollectionAssert.AreEqual((byte[])[.. TenBytesOfTus[..4], .. TenBytesOfTus[..4]], ReadStored(tus.FileSystem, "new.bin"));
    }

    [TestMethod]
    public async Task AnswerAsync_FinalUploadTheStoreRefusesAsOutOfSpace_Is507AndKeepsThePartialUploads()
    {
        var faults = new ScriptedFaultPlan(new FaultRule("f1", FaultKind.OutOfSpace) { Listener = "http://127.0.0.1:18050/" });
        var tus = new TusHarness(this) { StoreFaults = faults };
        await tus.SendAsync("POST", "/part", Tus(("Upload-Length", "4"), ("Upload-Concat", "partial"), ("Content-Type", OffsetStream)), Body(TenBytesOfTus[..4]));

        var final = await tus.SendAsync("POST", "/new.bin", Tus(("Upload-Concat", $"final;{FirstUploadUrl}")));

        Assert.AreEqual(507, final.Status.Code);
        Assert.AreEqual(200, (await tus.SendAsync("HEAD", FirstUploadUrl, Tus())).Status.Code);
    }

    [TestMethod]
    public async Task AnswerAsync_PartialUploadThatIsWhole_IsNeverStoredAsAFile()
    {
        var tus = new TusHarness(this);
        await tus.SendAsync("POST", "/part.bin", Tus(("Upload-Length", "4"), ("Upload-Concat", "partial")));

        var patched = await tus.PatchAsync(FirstUploadUrl, 0, TenBytesOfTus[..4]);

        Assert.AreEqual(204, patched.Status.Code);
        Assert.ThrowsExactly<FileNotFoundException>(() => ReadStored(tus.FileSystem, "part.bin"));
    }

    [TestMethod]
    public async Task AnswerAsync_DeferredLengthAndConcatenationWithNoUploadLimit_AreAccepted()
    {
        var tus = new TusHarness(this) { Limits = ExchangeLimits.Default with { MaxUploadBytes = 0 } };
        await tus.SendAsync("POST", "/part", Tus(("Upload-Defer-Length", "1"), ("Upload-Concat", "partial")));
        var unsetLength = await tus.SendAsync("POST", "/early.bin", Tus(("Upload-Concat", $"final;{FirstUploadUrl}")));
        var setLength = await tus.SendAsync("PATCH", FirstUploadUrl, OffsetPatch(0, ("Upload-Length", "4")), Body(TenBytesOfTus[..4]));

        var final = await tus.SendAsync("POST", "/joined.bin", Tus(("Upload-Concat", $"final;{FirstUploadUrl}")));

        Assert.AreEqual(400, unsetLength.Status.Code);
        Assert.AreEqual(204, setLength.Status.Code);
        Assert.AreEqual(201, final.Status.Code);
        CollectionAssert.AreEqual(TenBytesOfTus[..4], ReadStored(tus.FileSystem, "joined.bin"));
    }

    [TestMethod]
    public void TusChecksum_TryRead_AcceptsNoFieldAndSha1AndRefusesTheRest()
    {
        var digest = Convert.ToBase64String(SHA1.HashData("abc"u8));

        Assert.IsTrue(TusChecksum.TryRead(null, out var none));
        Assert.IsNull(none);
        Assert.IsTrue(TusChecksum.TryRead("sha1 " + digest, out var expected));
        Assert.IsTrue(TusChecksum.Matches(expected!, "abc"u8.ToArray()));
        Assert.IsFalse(TusChecksum.Matches(expected!, "abd"u8.ToArray()));
        Assert.IsFalse(TusChecksum.TryRead("sha256 " + digest, out _));
        Assert.IsFalse(TusChecksum.TryRead("sha1 " + digest + " x", out _));
        Assert.IsFalse(TusChecksum.TryRead("sha1 !", out _));
        Assert.IsFalse(TusChecksum.TryRead("sha1 YWJj", out _));
    }

    [TestMethod]
    public void ResumableUploads_SetLength_SetsOnceAndRefusesWhatCannotBe()
    {
        var book = new ResumableUploads(ResumableUploads.DefaultLifetime);
        book.Create("deferred", "/a", ResumableUploadState.UnknownLength, null, Now);
        book.Append("deferred", 0, "abcd"u8, Now);

        Assert.AreEqual(ResumableLengthOutcome.Missing, book.SetLength("none", 5));
        Assert.AreEqual(ResumableLengthOutcome.BelowOffset, book.SetLength("deferred", 3));
        Assert.AreEqual(ResumableLengthOutcome.Set, book.SetLength("deferred", 6));
        Assert.AreEqual(ResumableLengthOutcome.Set, book.SetLength("deferred", 6));
        Assert.AreEqual(ResumableLengthOutcome.Conflicts, book.SetLength("deferred", 7));
        Assert.AreEqual(6L, book.Find("deferred")!.Length);
    }

    [TestMethod]
    public void ResumableUploads_Concatenate_JoinsWholePartialUploadsAndSaysWhyItCannot()
    {
        var book = new ResumableUploads(ResumableUploads.DefaultLifetime);
        book.Create("a", "/a", 2, null, Now, isPartial: true);
        book.Create("b", "/b", 3, null, Now, isPartial: true);
        book.Create("plain", "/p", 1, null, Now);
        book.Append("a", 0, "ab"u8, Now);

        Assert.AreEqual(ResumableConcatenationOutcome.Missing, book.Concatenate(["a", "none"]).Outcome);
        Assert.AreEqual(ResumableConcatenationOutcome.NotPartial, book.Concatenate(["plain"]).Outcome);
        Assert.AreEqual(ResumableConcatenationOutcome.Incomplete, book.Concatenate(["a", "b"]).Outcome);
        book.Append("b", 0, "cde"u8, Now);
        var joined = book.Concatenate(["b", "a"]);

        Assert.AreEqual(ResumableConcatenationOutcome.Joined, joined.Outcome);
        CollectionAssert.AreEqual("cdeab"u8.ToArray(), joined.Bytes);
        Assert.IsNotNull(book.Find("a"));
        Assert.ThrowsExactly<ArgumentNullException>(() => book.Concatenate(null!));
    }

    [TestMethod]
    public void ResumableUploads_SnapshotThenRestore_KeepsAPartialUploadPartial()
    {
        var book = new ResumableUploads(ResumableUploads.DefaultLifetime);
        book.Create("a", "/a", 2, null, Now, isPartial: true);

        book.Restore(book.Snapshot());

        Assert.IsTrue(book.Find("a")!.IsPartial);
    }
}
