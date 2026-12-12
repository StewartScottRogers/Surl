namespace Surl.Http3;

[TestClass]
public sealed class Http3TestQuicClientTests
{
    [TestMethod]
    public void ReadFrames_AFrameWhoseBodyHasNotAllArrived_IsLeftOutUntilItHas()
    {
        // A DATA frame of 5 bytes, 3 of them arrived: the server's reply is still crossing QUIC packets.
        byte[] arrivedSoFar = [0x00, 0x02, 0xAA, 0xBB, 0x00, 0x05, 0x01, 0x02, 0x03];

        var frames = Http3TestQuicClient.ReadFrames(arrivedSoFar);

        Assert.HasCount(1, frames);
        CollectionAssert.AreEqual(new byte[] { 0xAA, 0xBB }, frames[0].Payload);
    }

    [TestMethod]
    public void ReadFrames_AFrameHeaderCutShort_IsLeftOutUntilItHasArrived()
    {
        // The type, then a two-byte length of which one byte arrived.
        byte[] arrivedSoFar = [0x00, 0x00, 0x00, 0x40];

        var frames = Http3TestQuicClient.ReadFrames(arrivedSoFar);

        Assert.HasCount(1, frames);
        Assert.AreEqual(0UL, frames[0].Type);
        Assert.IsEmpty(frames[0].Payload);
    }

    [TestMethod]
    public void ReadFrames_ATypeCutShort_IsLeftOut()
    {
        byte[] arrivedSoFar = [0x40];

        var frames = Http3TestQuicClient.ReadFrames(arrivedSoFar);

        Assert.IsEmpty(frames);
    }

    [TestMethod]
    public void ReadFrames_AZeroLengthFrame_HasAnEmptyPayload()
    {
        var frames = Http3TestQuicClient.ReadFrames([0x00, 0x00]);

        Assert.HasCount(1, frames);
        Assert.IsEmpty(frames[0].Payload);
    }
}
