using System.Security.Cryptography;
using Surl.HttpServing;

namespace Surl.Protocol.Http;

[TestClass]
public sealed class ReceivedBytesCutBodyTests
{
    private static readonly byte[] TenBytes = "0123456789"u8.ToArray();

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public async Task CopyToAsync_PastTheLimit_HandsOnTheLimitBytesThenCuts()
    {
        var cuts = 0;
        var inner = new UnitTestCopyingRequestBody(TenBytes);
        var body = new ReceivedBytesCutBody(inner, 6, () => cuts++);
        using var destination = new MemoryStream();

        var outcome = await body.CopyToAsync(destination, TestContext.CancellationToken);

        Assert.AreEqual(HttpRequestBodyDiscardOutcome.Incomplete, outcome);
        Assert.IsTrue(body.WasCut);
        Assert.AreEqual(1, cuts);
        CollectionAssert.AreEqual("012345"u8.ToArray(), destination.ToArray());
    }

    [TestMethod]
    public async Task CopyToAsync_ALimitAtTheBodysEnd_Cuts()
    {
        var body = new ReceivedBytesCutBody(new UnitTestCopyingRequestBody(TenBytes), 10, () => { });
        using var destination = new MemoryStream();

        var outcome = await body.CopyToAsync(destination, TestContext.CancellationToken);

        Assert.AreEqual(HttpRequestBodyDiscardOutcome.Incomplete, outcome);
        Assert.IsTrue(body.WasCut);
        Assert.HasCount(10, destination.ToArray());
    }

    [TestMethod]
    public async Task DiscardAsync_PastTheLimit_HashesOnlyTheLimitBytes()
    {
        var body = new ReceivedBytesCutBody(new UnitTestCopyingRequestBody(TenBytes), 6, () => { });
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);

        var outcome = await body.DiscardAsync(hash, TestContext.CancellationToken);

        Assert.AreEqual(HttpRequestBodyDiscardOutcome.Incomplete, outcome);
        CollectionAssert.AreEqual(SHA256.HashData("012345"u8), hash.GetHashAndReset());
    }

    [TestMethod]
    public async Task DiscardAsync_WithNoHash_StillCuts()
    {
        var body = new ReceivedBytesCutBody(new UnitTestCopyingRequestBody(TenBytes), 6, () => { });

        var outcome = await body.DiscardAsync(null, TestContext.CancellationToken);

        Assert.AreEqual(HttpRequestBodyDiscardOutcome.Incomplete, outcome);
        Assert.IsTrue(body.WasCut);
    }

    [TestMethod]
    public async Task CopyToAsync_ABodyShorterThanTheLimit_IsReadWholeAndNotCut()
    {
        var cuts = 0;
        var body = new ReceivedBytesCutBody(new UnitTestCopyingRequestBody(TenBytes), 11, () => cuts++);
        using var destination = new MemoryStream();

        var outcome = await body.CopyToAsync(destination, TestContext.CancellationToken);

        Assert.AreEqual(HttpRequestBodyDiscardOutcome.Discarded, outcome);
        Assert.IsFalse(body.WasCut);
        Assert.AreEqual(0, cuts);
        CollectionAssert.AreEqual(TenBytes, destination.ToArray());
    }

    [TestMethod]
    public async Task CopyToAsync_ALimitOfZeroOnAnAnnouncedBody_CutsOnceWithoutReading()
    {
        var cuts = 0;
        var inner = new UnitTestCopyingRequestBody(TenBytes);
        var body = new ReceivedBytesCutBody(inner, 0, () => cuts++);

        await body.CopyToAsync(new MemoryStream(), TestContext.CancellationToken);
        await body.CopyToAsync(new MemoryStream(), TestContext.CancellationToken);

        Assert.AreEqual(1, cuts);
        Assert.AreEqual(0, inner.CopyCount);
    }

    [TestMethod]
    public async Task CopyToAsync_ALimitOfZeroOnAnUnannouncedBody_ReadsAndDoesNotCut()
    {
        var inner = new UnitTestCopyingRequestBody([], isAnnounced: false);
        var body = new ReceivedBytesCutBody(inner, 0, () => { });

        var outcome = await body.CopyToAsync(new MemoryStream(), TestContext.CancellationToken);

        Assert.AreEqual(HttpRequestBodyDiscardOutcome.Discarded, outcome);
        Assert.IsFalse(body.WasCut);
    }

    [TestMethod]
    public async Task CopyToAsync_AnEmptyWriteUnderALimit_ChangesNothing()
    {
        var body = new ReceivedBytesCutBody(new UnitTestStreamTestingBody(), 5, () => { });

        var outcome = await body.CopyToAsync(new MemoryStream(), TestContext.CancellationToken);

        Assert.AreEqual(HttpRequestBodyDiscardOutcome.Discarded, outcome);
    }

    [TestMethod]
    public void CopyToAsync_NullDestination_Throws()
    {
        var body = new ReceivedBytesCutBody(new UnitTestCopyingRequestBody(TenBytes), 5, () => { });

        Assert.ThrowsExactly<ArgumentNullException>(() => body.CopyToAsync(null!, TestContext.CancellationToken));
    }

    [TestMethod]
    public void Properties_AreTheInnerBodys()
    {
        var body = new ReceivedBytesCutBody(new UnitTestCopyingRequestBody(TenBytes, isReadable: false, isAnnounced: false), 5, () => { });

        Assert.IsFalse(body.IsReadable);
        Assert.IsFalse(body.IsAnnounced);
        Assert.IsNull(body.AnnouncedLength);
    }

    // Writes nothing and probes the sink stream's members the way a body never does.
    private sealed class UnitTestStreamTestingBody : IHttpRequestBody
    {
        public bool IsAnnounced => true;

        public long? AnnouncedLength => null;

        public bool IsReadable => true;

        public Task<HttpRequestBodyDiscardOutcome> DiscardAsync(IncrementalHash? bodyHash, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public async Task<HttpRequestBodyDiscardOutcome> CopyToAsync(Stream destination, CancellationToken cancellationToken)
        {
            Assert.IsFalse(destination.CanRead);
            Assert.IsFalse(destination.CanSeek);
            Assert.IsTrue(destination.CanWrite);
            Assert.ThrowsExactly<NotSupportedException>(() => destination.Length);
            Assert.ThrowsExactly<NotSupportedException>(() => destination.Position);
            Assert.ThrowsExactly<NotSupportedException>(() => destination.Position = 1);
            Assert.ThrowsExactly<NotSupportedException>(() => destination.Read(new byte[1], 0, 1));
            Assert.ThrowsExactly<NotSupportedException>(() => destination.Seek(0, SeekOrigin.Begin));
            Assert.ThrowsExactly<NotSupportedException>(() => destination.SetLength(1));
            Assert.ThrowsExactly<NotSupportedException>(() => destination.Write(new byte[1], 0, 1));
            destination.Flush();
            await destination.WriteAsync(ReadOnlyMemory<byte>.Empty, cancellationToken);

            return HttpRequestBodyDiscardOutcome.Discarded;
        }
    }
}
