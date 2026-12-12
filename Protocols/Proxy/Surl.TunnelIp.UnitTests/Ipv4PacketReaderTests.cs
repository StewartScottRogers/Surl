namespace Surl.TunnelIp;

[TestClass]
public sealed class Ipv4PacketReaderTests
{
    [TestMethod]
    public void Read_HandWrittenUdpPacket_GivesItsFields()
    {
        var result = Ipv4PacketReader.Read(TunnelTestPackets.UdpPacket());

        Assert.AreEqual(Ipv4ReadOutcome.Accepted, result.Outcome);
        var packet = result.Packet!;
        Assert.AreEqual(TunnelTestPackets.Client, packet.Source);
        Assert.AreEqual(TunnelTestPackets.Tunnel, packet.Destination);
        Assert.AreEqual(Ipv4Protocols.Udp, packet.Protocol);
        Assert.AreEqual((ushort)0x1234, packet.Identification);
        Assert.AreEqual((byte)64, packet.TimeToLive);
        Assert.HasCount(10, packet.Payload.ToArray());
    }

    [TestMethod]
    public void Read_BytesAfterTheTotalLength_AreIgnored()
    {
        byte[] padded = [.. TunnelTestPackets.UdpPacket(), 0, 0];

        var result = Ipv4PacketReader.Read(padded);

        Assert.AreEqual(Ipv4ReadOutcome.Accepted, result.Outcome);
        Assert.HasCount(10, result.Packet!.Payload.ToArray());
    }

    [TestMethod]
    public void Read_FewerThanTwentyBytes_IsTruncated()
    {
        Assert.AreEqual(Ipv4ReadOutcome.Truncated, Ipv4PacketReader.Read(new byte[19]).Outcome);
    }

    [TestMethod]
    public void Read_VersionSix_IsNotIpv4()
    {
        var packet = TunnelTestPackets.UdpPacket();
        packet[0] = 0x65;

        Assert.AreEqual(Ipv4ReadOutcome.NotIpv4, Ipv4PacketReader.Read(TunnelTestPackets.WithCorrectHeaderChecksum(packet)).Outcome);
    }

    [TestMethod]
    public void Read_HeaderOfFourWords_IsInvalidHeaderLength()
    {
        var packet = TunnelTestPackets.UdpPacket();
        packet[0] = 0x44;

        Assert.AreEqual(Ipv4ReadOutcome.InvalidHeaderLength, Ipv4PacketReader.Read(TunnelTestPackets.WithCorrectHeaderChecksum(packet)).Outcome);
    }

    [TestMethod]
    public void Read_HeaderOfSixWords_IsOptionsNotSupported()
    {
        var packet = TunnelTestPackets.UdpPacket();
        packet[0] = 0x46;

        Assert.AreEqual(Ipv4ReadOutcome.OptionsNotSupported, Ipv4PacketReader.Read(packet).Outcome);
    }

    [TestMethod]
    public void Read_WrongHeaderChecksum_IsBadHeaderChecksum()
    {
        var packet = TunnelTestPackets.UdpPacket();
        packet[11] ^= 0x01;

        Assert.AreEqual(Ipv4ReadOutcome.BadHeaderChecksum, Ipv4PacketReader.Read(packet).Outcome);
    }

    [TestMethod]
    [DataRow((byte)31)]
    [DataRow((byte)19)]
    public void Read_TotalLengthBeyondTheBytesOrBelowTheHeader_IsTotalLengthMismatch(byte totalLength)
    {
        var packet = TunnelTestPackets.UdpPacket();
        packet[3] = totalLength;

        Assert.AreEqual(Ipv4ReadOutcome.TotalLengthMismatch, Ipv4PacketReader.Read(TunnelTestPackets.WithCorrectHeaderChecksum(packet)).Outcome);
    }

    [TestMethod]
    [DataRow(6, (byte)0x60)]
    [DataRow(7, (byte)0x01)]
    public void Read_MoreFragmentsOrAFragmentOffset_IsFragment(int index, byte value)
    {
        var packet = TunnelTestPackets.UdpPacket();
        packet[index] = value;

        Assert.AreEqual(Ipv4ReadOutcome.Fragment, Ipv4PacketReader.Read(TunnelTestPackets.WithCorrectHeaderChecksum(packet)).Outcome);
    }
}
