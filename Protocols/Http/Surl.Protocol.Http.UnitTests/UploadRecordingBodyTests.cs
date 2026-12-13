using System.Security.Cryptography;
using Surl.HttpServing;

namespace Surl.Protocol.Http;

/// <summary>The body that is recorded as its real consumer reads it (ADR-0221, BL-2887).</summary>
[TestClass]
public sealed class UploadRecordingBodyTests
{
    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public async Task CopyToAsync_ReadingAWholeBody_PassesEveryByteOnAndRecordsThem()
    {
        var recording = new UploadRecordingBody(new UnitTestCopyingRequestBody([1, 2, 3, 4, 5, 6]), 100);
        using var destination = new MemoryStream();

        var outcome = await recording.CopyToAsync(destination, TestContext.CancellationToken);

        Assert.AreEqual(HttpRequestBodyDiscardOutcome.Discarded, outcome);
        Assert.AreEqual(HttpRequestBodyDiscardOutcome.Discarded, recording.Outcome);
        CollectionAssert.AreEqual(new byte[] { 1, 2, 3, 4, 5, 6 }, destination.ToArray());
        CollectionAssert.AreEqual(new byte[] { 1, 2, 3, 4, 5, 6 }, recording.Received);
        Assert.IsFalse(recording.IsTruncated);
        Assert.IsFalse(recording.WasCutByFault);
    }

    [TestMethod]
    public async Task CopyToAsync_ReadingPastTheLimit_RecordsTheFirstBytesAndMarksItTruncated()
    {
        var recording = new UploadRecordingBody(new UnitTestCopyingRequestBody([1, 2, 3, 4, 5, 6]), 2);
        using var destination = new MemoryStream();

        await recording.CopyToAsync(destination, TestContext.CancellationToken);

        Assert.HasCount(6, destination.ToArray());
        CollectionAssert.AreEqual(new byte[] { 1, 2 }, recording.Received);
        Assert.IsTrue(recording.IsTruncated);
    }

    [TestMethod]
    public async Task DiscardAsync_AndTheAnnouncements_AreTheInnerBodys()
    {
        var recording = new UploadRecordingBody(new DiscardingBody(), 2);

        var outcome = await recording.DiscardAsync(null, TestContext.CancellationToken);

        Assert.AreEqual(HttpRequestBodyDiscardOutcome.Discarded, outcome);
        Assert.IsNull(recording.Outcome);
        Assert.IsTrue(recording.IsAnnounced);
        Assert.IsTrue(recording.IsReadable);
        Assert.IsNull(recording.AnnouncedLength);
    }

    [TestMethod]
    public async Task WasCutByFault_AfterTheInnerBodyWasCut_IsTrue()
    {
        var cut = new ReceivedBytesCutBody(new UnitTestCopyingRequestBody([1, 2, 3, 4, 5, 6]), 2, () => { });
        var recording = new UploadRecordingBody(cut, 100);

        var outcome = await recording.CopyToAsync(new MemoryStream(), TestContext.CancellationToken);

        Assert.AreEqual(HttpRequestBodyDiscardOutcome.Incomplete, outcome);
        Assert.IsTrue(recording.WasCutByFault);
        CollectionAssert.AreEqual(new byte[] { 1, 2 }, recording.Received);
    }

    private sealed class DiscardingBody : IHttpRequestBody
    {
        public bool IsAnnounced => true;

        public long? AnnouncedLength => null;

        public bool IsReadable => true;

        public Task<HttpRequestBodyDiscardOutcome> DiscardAsync(IncrementalHash? bodyHash, CancellationToken cancellationToken) =>
            Task.FromResult(HttpRequestBodyDiscardOutcome.Discarded);

        public Task<HttpRequestBodyDiscardOutcome> CopyToAsync(Stream destination, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
    }
}
