namespace Surl.TunnelIp;

[TestClass]
public sealed class InternetChecksumTests
{
    // RFC 1071, section 3: the bytes 00 01 f2 03 f4 f5 f6 f7 sum to 2ddf0, fold to ddf2, and complement to 220d.
    private static readonly byte[] Rfc1071Example = [0x00, 0x01, 0xF2, 0x03, 0xF4, 0xF5, 0xF6, 0xF7];

    [TestMethod]
    public void Add_Rfc1071Example_SumsToTheRfcsUnfoldedSum()
    {
        var sum = InternetChecksum.Add(Rfc1071Example, 0);

        Assert.AreEqual(0x2DDF0u, sum);
    }

    [TestMethod]
    public void Finish_Rfc1071Example_FoldsAndComplements()
    {
        var checksum = InternetChecksum.Finish(0x2DDF0u);

        Assert.AreEqual((ushort)0x220D, checksum);
    }

    [TestMethod]
    public void Compute_BytesFollowedByTheirChecksum_IsZero()
    {
        byte[] withChecksum = [.. Rfc1071Example, 0x22, 0x0D];

        Assert.AreEqual((ushort)0, InternetChecksum.Compute(withChecksum));
    }

    [TestMethod]
    public void Compute_OddLength_PadsTheLastByteOnTheRightWithZero()
    {
        // 0x1234 + 0x5600 = 0x6834; its complement is 0x97CB.
        Assert.AreEqual((ushort)0x97CB, InternetChecksum.Compute([0x12, 0x34, 0x56]));
    }

    [TestMethod]
    public void Compute_NoBytes_IsAllOnes()
    {
        Assert.AreEqual((ushort)0xFFFF, InternetChecksum.Compute([]));
    }
}
