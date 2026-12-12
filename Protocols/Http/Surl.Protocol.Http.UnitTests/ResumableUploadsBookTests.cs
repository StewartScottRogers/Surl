using System.Text;

namespace Surl.Protocol.Http;

/// <summary>The resumable upload book's protocol, staged-byte reading, snapshot, restore and clear (ADR-0221 decision 8; BL-2814).</summary>
[TestClass]
public sealed class ResumableUploadsBookTests
{
    private static readonly DateTimeOffset Start = new(2026, 12, 11, 10, 0, 0, TimeSpan.Zero);

    [TestMethod]
    public void Create_WithAProtocol_KeepsItInTheStateAndDefaultsToTus()
    {
        var book = new ResumableUploads(TimeSpan.FromMinutes(5));

        var tus = book.Create("a", "/a", 5, null, Start);
        var draft = book.Create("b", "/b", 5, "m", Start, ResumableUploadState.DraftProtocol);

        Assert.AreEqual(ResumableUploadState.TusProtocol, tus!.Protocol);
        Assert.AreEqual(ResumableUploadState.DraftProtocol, draft!.Protocol);
        Assert.AreEqual(ResumableUploadState.DraftProtocol, book.Find("b")!.Protocol);
    }

    [TestMethod]
    public void ReadStaged_AnUploadAndAMissingOne_GivesACopyOfTheBytesOrNull()
    {
        var book = new ResumableUploads(TimeSpan.FromMinutes(5));
        book.Create("a", "/a", 5, null, Start);
        book.Append("a", 0, "abc"u8, Start);

        Assert.AreEqual("abc", Encoding.ASCII.GetString(book.ReadStaged("a")!));
        Assert.IsNull(book.ReadStaged("none"));
    }

    [TestMethod]
    public void SnapshotThenRestore_PutsBackEveryUploadWithBytesProtocolMetadataAndExpiry()
    {
        var book = new ResumableUploads(TimeSpan.FromMinutes(5));
        book.Create("a", "/a", 5, "meta", Start, ResumableUploadState.DraftProtocol);
        book.Append("a", 0, "abc"u8, Start.AddMinutes(1));
        var before = book.Find("a");
        var snapshot = book.Snapshot();
        book.Append("a", 3, "d"u8, Start.AddMinutes(2));
        book.Create("b", "/b", 5, null, Start);

        book.Restore(snapshot);

        CollectionAssert.AreEqual(new[] { "a" }, book.Ids.ToArray());
        Assert.AreEqual(before, book.Find("a"));
        Assert.AreEqual("abc", Encoding.ASCII.GetString(book.ReadStaged("a")!));
    }

    [TestMethod]
    public void Restore_ANullSnapshot_Throws() =>
        Assert.ThrowsExactly<ArgumentNullException>(() => new ResumableUploads(TimeSpan.FromMinutes(5)).Restore(null!));

    [TestMethod]
    public void Clear_DropsEveryUploadAndNamesThem()
    {
        var book = new ResumableUploads(TimeSpan.FromMinutes(5));
        book.Create("a", "/a", 5, null, Start);
        book.Create("b", "/b", 5, null, Start);

        var dropped = book.Clear();

        CollectionAssert.AreEqual(new[] { "a", "b" }, dropped.ToArray());
        Assert.IsEmpty(book.Ids);
    }

    [TestMethod]
    public void Append_ToAnUploadOfUnknownLength_HasRoomToTheStagingLimitAndOnlyUploadCompleteFinishesIt()
    {
        var book = new ResumableUploads(TimeSpan.FromMinutes(5), 100);
        book.Create("a", "/a", ResumableUploadState.UnknownLength, null, Start, ResumableUploadState.DraftProtocol);

        var room = book.RoomFor("a");
        var byLength = book.Append("a", 0, "abc"u8, Start);
        var incomplete = book.Append("a", 3, "de"u8, Start, ResumableCompletion.Incomplete);
        var complete = book.Append("a", 5, "f"u8, Start, ResumableCompletion.Complete);

        Assert.AreEqual(100, room);
        Assert.AreEqual(ResumableAppendOutcome.Appended, byLength.Outcome);
        Assert.AreEqual(ResumableAppendOutcome.Appended, incomplete.Outcome);
        Assert.AreEqual(ResumableAppendOutcome.Completed, complete.Outcome);
        Assert.AreEqual("abcdef", Encoding.ASCII.GetString(complete.CompletedBytes!));
        Assert.IsEmpty(book.Ids);
    }

    [TestMethod]
    [DataRow(ResumableCompletion.Complete, 3, ResumableAppendOutcome.LengthMismatch)]
    [DataRow(ResumableCompletion.Complete, 4, ResumableAppendOutcome.Completed)]
    [DataRow(ResumableCompletion.Incomplete, 4, ResumableAppendOutcome.LengthMismatch)]
    [DataRow(ResumableCompletion.Incomplete, 3, ResumableAppendOutcome.Appended)]
    public void Append_ToAnUploadOfKnownLength_CompletionMustAgreeWithTheLength(ResumableCompletion completion, int count, ResumableAppendOutcome expected)
    {
        var book = new ResumableUploads(TimeSpan.FromMinutes(5));
        book.Create("a", "/a", 4, null, Start, ResumableUploadState.DraftProtocol);

        var result = book.Append("a", 0, "abcd"u8[..count], Start, completion);

        Assert.AreEqual(expected, result.Outcome);
        Assert.AreEqual(expected is ResumableAppendOutcome.LengthMismatch ? 0 : count, result.State!.Offset);
    }
}
