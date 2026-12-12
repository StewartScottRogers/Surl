namespace Surl.Cryptography.Voprf.UnitTests;

[TestClass]
public sealed class ByteTranscriptTests
{
    [TestMethod]
    public void AppendWithLength_PutsTwoBigEndianLengthBytesFirst()
    {
        var bytes = new ByteTranscript().AppendWithLength([7, 8, 9]).Append([1]).ToArray();

        CollectionAssert.AreEqual(new byte[] { 0, 3, 7, 8, 9, 1 }, bytes);
    }

    [TestMethod]
    public void AppendUInt16_WritesTwoBigEndianBytes()
    {
        var bytes = new ByteTranscript().AppendUInt16(0x0102).AppendUInt16(65535).ToArray();

        CollectionAssert.AreEqual(new byte[] { 1, 2, 255, 255 }, bytes);
    }

    [TestMethod]
    public void AppendUInt16_OverSixtyFiveThousand_Throws()
    {
        var transcript = new ByteTranscript();

        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => transcript.AppendUInt16(65536));
    }

    [TestMethod]
    public void AppendWithLength_OverSixtyFiveThousandBytes_Throws()
    {
        var transcript = new ByteTranscript();
        var tooLong = new byte[65536];

        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => transcript.AppendWithLength(tooLong));
    }
}
