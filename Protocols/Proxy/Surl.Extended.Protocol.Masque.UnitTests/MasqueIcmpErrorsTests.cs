namespace Surl.Extended.Protocol.Masque;

/// <summary>The ICMP error messages of RFC 792, written byte by byte.</summary>
[TestClass]
public sealed class MasqueIcmpErrorsTests
{
    [TestMethod]
    public void DestinationUnreachable_ShortOffendingPacket_QuotesAllOfItWithAValidChecksum()
    {
        byte[] offending = [0x45, 0, 0, 0x1C];

        var message = MasqueIcmpErrors.DestinationUnreachable(MasqueIcmpErrors.AdministrativelyProhibited, offending);

        Assert.AreEqual("030D", Convert.ToHexString(message[..2]));
        CollectionAssert.AreEqual(offending, message[8..]);
        Assert.AreEqual(0, UnitTestIpPackets.Checksum(message));
    }

    [TestMethod]
    public void TimeExceeded_LongOffendingPacket_QuotesTheHeaderAndTheFirstEightBytes()
    {
        var offending = UnitTestIpPackets.UdpPacket(1, 2, new byte[100]);

        var message = MasqueIcmpErrors.TimeExceeded(offending);

        Assert.AreEqual("0B00", Convert.ToHexString(message[..2]));
        CollectionAssert.AreEqual(offending[..28], message[8..]);
        Assert.AreEqual(0, UnitTestIpPackets.Checksum(message));
    }

    [TestMethod]
    public void Codes_AreThoseOfRfc792AndRfc1812()
    {
        byte[] codes = [MasqueIcmpErrors.HostUnreachable, MasqueIcmpErrors.ProtocolUnreachable, MasqueIcmpErrors.PortUnreachable, MasqueIcmpErrors.AdministrativelyProhibited];

        CollectionAssert.AreEqual(new byte[] { 1, 2, 3, 13 }, codes);
    }
}
