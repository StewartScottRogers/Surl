using System.Text;
using Surl.HttpMessage;
using Surl.HttpServing;
using Surl.Protocol.Abstractions;
using static Surl.Protocol.Http.HttpServerHarness;

namespace Surl.Protocol.Http;

/// <summary>
/// A <c>PUT</c> with <c>Content-Range</c> patches the stored file at the range's offset, or is
/// refused <c>400</c> and changes nothing (RFC 9110 section 14.5; ADR-0133, amendment 3), as the
/// bytes recorded from pinned upstream curl 8.21.0 show (<c>Fixtures/put-resumed-204</c>,
/// <c>put-resumed-whole-204</c>, <c>put-range-length-mismatch-400</c>).
/// </summary>
public sealed partial class HttpRequestAnswererTests
{
    private const string Alphabet = "abcdefghijklmnopqrstuvw";

    [TestMethod]
    [DataRow("0123456789", DisplayName = "A file holding only the first part")]
    [DataRow("0123456789##########################", DisplayName = "A longer file, cut at the complete length")]
    public async Task ServeAsync_RecordedResumedPut_PatchesTheFileFromTheOffset(string stored)
    {
        var (fileSystem, store) = UploadStore();
        WriteStored(fileSystem, "p.txt", stored);

        var (connection, _) = await ServeWithStoreAsync(store, RecordedFixture.ReadRequestBytes("put-resumed-204"));

        CollectionAssert.AreEqual(RecordedFixture.ReadBytes("put-resumed-204", "response.bin"), connection.WrittenBytes);
        Assert.AreEqual("0123456789klmnopqrstuvw", Latin1(ReadStored(fileSystem, "p.txt")));
    }

    [TestMethod]
    public async Task ServeAsync_RecordedResumeFromZeroOverALongerFile_LeavesTheFileSent()
    {
        var (fileSystem, store) = UploadStore();
        WriteStored(fileSystem, "p.txt", new string('#', 40));

        var (connection, _) = await ServeWithStoreAsync(store, RecordedFixture.ReadRequestBytes("put-resumed-whole-204"));

        CollectionAssert.AreEqual(RecordedFixture.ReadBytes("put-resumed-whole-204", "response.bin"), connection.WrittenBytes);
        Assert.AreEqual(Alphabet, Latin1(ReadStored(fileSystem, "p.txt")));
    }

    [TestMethod]
    public async Task ServeAsync_RecordedRangeUploadSendingMoreThanItsRange_IsRefusedAndTheFileStands()
    {
        var (fileSystem, store) = UploadStore();
        WriteStored(fileSystem, "p.txt", "old bytes");

        var (connection, _) = await ServeWithStoreAsync(store, RecordedFixture.ReadRequestBytes("put-range-length-mismatch-400"));

        CollectionAssert.AreEqual(RecordedFixture.ReadBytes("put-range-length-mismatch-400", "response.bin"), connection.WrittenBytes);
        Assert.AreEqual("old bytes", Latin1(ReadStored(fileSystem, "p.txt")));
    }

    [TestMethod]
    [DataRow("bytes 2-4/*", "01XYZ56789", DisplayName = "In the middle, length unknown")]
    [DataRow("bytes 2-4/20", "01XYZ56789", DisplayName = "In the middle of a longer whole")]
    [DataRow("Bytes 10-12/13", "0123456789XYZ", DisplayName = "Appended, the unit in any case")]
    [DataRow("bytes 2-4/5", "01XYZ", DisplayName = "The last part of a shorter whole")]
    public async Task AnswerAsync_PartialPut_PatchesTheStoredFile(string contentRange, string expected)
    {
        var (fileSystem, store) = UploadStore();
        WriteStored(fileSystem, "p.txt", "0123456789");

        var answer = await UploadAnswerer(store).AnswerAsync(PartialPut(contentRange, "XYZ"), TestContext.CancellationToken);

        Assert.AreEqual(204, answer.Status.Code);
        Assert.AreEqual(expected, Latin1(ReadStored(fileSystem, "p.txt")));
    }

    [TestMethod]
    [DataRow("bytes 5-5/10", "0123456789", "01234X6789", DisplayName = "One byte in the middle")]
    [DataRow("bytes 9-9/10", "012345678", "012345678X", DisplayName = "The one byte left of a resumed upload")]
    public async Task AnswerAsync_PartialPutOfASingleByte_PatchesThatByte(string contentRange, string stored, string expected)
    {
        var (fileSystem, store) = UploadStore();
        WriteStored(fileSystem, "p.txt", stored);

        var answer = await UploadAnswerer(store).AnswerAsync(PartialPut(contentRange, "X"), TestContext.CancellationToken);

        Assert.AreEqual(204, answer.Status.Code);
        Assert.AreEqual(expected, Latin1(ReadStored(fileSystem, "p.txt")));
    }

    [TestMethod]
    public async Task AnswerAsync_PartialPutOfTheStartOfANewFile_CreatesIt()
    {
        var (fileSystem, store) = UploadStore();

        var answer = await UploadAnswerer(store).AnswerAsync(PartialPut("bytes 0-2/10", "XYZ"), TestContext.CancellationToken);

        Assert.AreEqual(201, answer.Status.Code);
        Assert.AreEqual("XYZ", Latin1(ReadStored(fileSystem, "p.txt")));
    }

    [TestMethod]
    [DataRow("bytes 11-13/14", DisplayName = "Past the end, leaving a gap")]
    [DataRow("bytes 0-3/10", DisplayName = "More bytes named than sent")]
    [DataRow("bytes 4-2/10", DisplayName = "Last before first")]
    [DataRow("bytes 2-4/4", DisplayName = "Last not inside the complete length")]
    [DataRow("bytes */10", DisplayName = "No range")]
    [DataRow("bytes 2-4", DisplayName = "No complete length")]
    [DataRow("bytes 2/10", DisplayName = "No last byte")]
    [DataRow("bytes +2-4/10", DisplayName = "A signed number")]
    [DataRow("bytes 2-4/ten", DisplayName = "A complete length that is no number")]
    [DataRow("bytes 0-9223372036854775807/*", DisplayName = "A range too long to count")]
    [DataRow("lines 2-4/10", DisplayName = "Another unit")]
    [DataRow("bytes", DisplayName = "The unit alone")]
    public async Task AnswerAsync_PartialPutThatCannotBeApplied_IsRefusedWith400AndTheFileStands(string contentRange)
    {
        var (fileSystem, store) = UploadStore();
        WriteStored(fileSystem, "p.txt", "0123456789");

        var answer = await UploadAnswerer(store).AnswerAsync(PartialPut(contentRange, "XYZ"), TestContext.CancellationToken);

        Assert.AreEqual(HttpStatus.BadRequest, answer.Status);
        Assert.IsTrue(answer.IsRefusal);
        Assert.AreEqual("0123456789", Latin1(ReadStored(fileSystem, "p.txt")));
    }

    [TestMethod]
    public async Task AnswerAsync_PutWithTwoContentRanges_IsRefusedWith400()
    {
        var (fileSystem, store) = UploadStore();
        WriteStored(fileSystem, "p.txt", "0123456789");
        var request = PartialPut("bytes 2-4/10", "XYZ");
        request = request with { Fields = [.. request.Fields, new("Content-Range", "bytes 2-4/10")] };

        var answer = await UploadAnswerer(store).AnswerAsync(request, TestContext.CancellationToken);

        Assert.AreEqual(HttpStatus.BadRequest, answer.Status);
        Assert.AreEqual("0123456789", Latin1(ReadStored(fileSystem, "p.txt")));
    }

    [TestMethod]
    public async Task AnswerAsync_PartialPutWhoseBodyDoesNotFillItsRange_IsRefusedAndOneThatDoesIsApplied()
    {
        var (fileSystem, store) = UploadStore();
        WriteStored(fileSystem, "p.txt", "0123456789");

        var shortAnswer = await UploadAnswerer(store).AnswerAsync(PartialPut("bytes 2-4/10", "XY"), TestContext.CancellationToken);
        var filledAnswer = await UploadAnswerer(store).AnswerAsync(PartialPut("bytes 2-4/10", "XYZ"), TestContext.CancellationToken);

        Assert.AreEqual(400, shortAnswer.Status.Code);
        Assert.AreEqual(204, filledAnswer.Status.Code);
        Assert.AreEqual("01XYZ56789", Latin1(ReadStored(fileSystem, "p.txt")));
    }

    [TestMethod]
    public async Task AnswerAsync_UnappliablePartialPutUnderABodyBoundLogin_IsJudgedThenRefused()
    {
        var (fileSystem, store) = UploadStore();
        WriteStored(fileSystem, "p.txt", "0123456789");
        var bodyCheck = new UnitTestRequestBodyCheck(_ => new HttpAuthenticationVerdict(HttpAuthenticationOutcome.Proceed, [], "ann"));

        var answer = await UploadAnswerer(store, BodyBoundLogin(bodyCheck)).AnswerAsync(PartialPut("bytes 20-22/30", "XYZ"), TestContext.CancellationToken);

        Assert.AreEqual(HttpStatus.BadRequest, answer.Status);
        Assert.HasCount(1, bodyCheck.JudgedBodySha256s);
        Assert.AreEqual("0123456789", Latin1(ReadStored(fileSystem, "p.txt")));
    }

    [TestMethod]
    public async Task AnswerAsync_PartialPutPastTheUploadLimit_IsRefusedWith413AndTheFileStands()
    {
        var (fileSystem, store) = UploadStore(maxUploadBytes: 11);
        WriteStored(fileSystem, "p.txt", "0123456789");

        var answer = await UploadAnswerer(store).AnswerAsync(PartialPut("bytes 10-12/13", "XYZ"), TestContext.CancellationToken);

        Assert.AreEqual(413, answer.Status.Code);
        Assert.AreEqual("0123456789", Latin1(ReadStored(fileSystem, "p.txt")));
    }

    private static HttpRequest PartialPut(string contentRange, string body) =>
        new("PUT", "/p.txt", "example.test", [new("Content-Range", contentRange)], new UnitTestCopyingRequestBody(Encoding.ASCII.GetBytes(body)));
}
