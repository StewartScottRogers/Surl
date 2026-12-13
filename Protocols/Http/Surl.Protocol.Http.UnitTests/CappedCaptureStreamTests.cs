namespace Surl.Protocol.Http;

/// <summary>The stream that keeps a request body's first bytes for read-back (ADR-0201).</summary>
[TestClass]
public sealed class CappedCaptureStreamTests
{
    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public async Task Write_PastTheLimit_KeepsTheFirstBytesAndMarksItTruncated()
    {
        using var stream = new CappedCaptureStream(5);

        stream.Write([1, 2, 3], 0, 3);
        await stream.WriteAsync(new byte[] { 4, 5, 6, 7 }, TestContext.CancellationToken);
        stream.Write([8]);

        CollectionAssert.AreEqual(new byte[] { 1, 2, 3, 4, 5 }, stream.Content());
        Assert.IsTrue(stream.IsTruncated);
        Assert.AreEqual(5, stream.Length);
        Assert.AreEqual(5, stream.Position);
    }

    [TestMethod]
    public async Task Write_WithAPassthrough_WritesEveryByteOnEvenPastTheLimit()
    {
        using var through = new MemoryStream();
        using var stream = new CappedCaptureStream(2, through);

        stream.Write([1, 2, 3]);
        await stream.WriteAsync(new byte[] { 4, 5 }, TestContext.CancellationToken);

        CollectionAssert.AreEqual(new byte[] { 1, 2, 3, 4, 5 }, through.ToArray());
        CollectionAssert.AreEqual(new byte[] { 1, 2 }, stream.Content());
    }

    [TestMethod]
    public void Write_WithinTheLimit_IsNotTruncated()
    {
        using var stream = new CappedCaptureStream(3);

        stream.Write([1, 2, 3]);
        stream.Flush();

        Assert.IsFalse(stream.IsTruncated);
        Assert.IsTrue(stream.CanWrite);
        Assert.IsFalse(stream.CanRead);
        Assert.IsFalse(stream.CanSeek);
    }

    [TestMethod]
    public void Read_Seek_SetLengthAndSetPosition_AreNotSupported()
    {
        using var stream = new CappedCaptureStream(3);

        Assert.ThrowsExactly<NotSupportedException>(() => stream.Read(new byte[1], 0, 1));
        Assert.ThrowsExactly<NotSupportedException>(() => stream.Seek(0, SeekOrigin.Begin));
        Assert.ThrowsExactly<NotSupportedException>(() => stream.SetLength(0));
        Assert.ThrowsExactly<NotSupportedException>(() => stream.Position = 0);
    }
}
