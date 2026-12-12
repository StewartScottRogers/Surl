using System.Net;

namespace Surl.TunnelIp;

[TestClass]
public sealed class Ipv6PacketTests
{
    /// <summary>The header of RFC 8200 section 3 field by field, then 2 bytes of data and 2 bytes of padding.</summary>
    private static byte[] HandWrittenPacket() =>
    [
        0x60, 0x00, 0x00, 0x00, // version 6, traffic class 0, flow label 0
        0x00, 0x02,             // payload length 2
        0x11,                   // next header 17, UDP
        0x40,                   // hop limit 64
        0x20, 0x01, 0x0D, 0xB8, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0x02, // source 2001:db8::2
        0x20, 0x01, 0x0D, 0xB8, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0x01, // destination 2001:db8::1
        0x68, 0x69,             // payload "hi"
        0x00, 0x00,             // padding a tunnel adds
    ];

    [TestMethod]
    public void Read_AHandWrittenPacket_GivesItsFieldsAndIgnoresPadding()
    {
        var result = Ipv6PacketReader.Read(HandWrittenPacket());

        Assert.AreEqual(Ipv6ReadOutcome.Accepted, result.Outcome);
        var packet = result.Packet!;
        Assert.AreEqual(Ipv6Wire.Client, packet.Source);
        Assert.AreEqual(Ipv6Wire.Tunnel, packet.Destination);
        Assert.AreEqual(Ipv6NextHeaders.Udp, packet.NextHeader);
        Assert.AreEqual((byte)64, packet.HopLimit);
        CollectionAssert.AreEqual(new byte[] { 0x68, 0x69 }, packet.Payload.ToArray());
    }

    [TestMethod]
    public void Read_FewerThan40Bytes_IsTruncated()
    {
        Assert.AreEqual(Ipv6ReadOutcome.Truncated, Ipv6PacketReader.Read(HandWrittenPacket().AsSpan(0, 39)).Outcome);
    }

    [TestMethod]
    public void Read_VersionFour_IsNotIpv6()
    {
        var bytes = HandWrittenPacket();
        bytes[0] = 0x45;

        Assert.AreEqual(Ipv6ReadOutcome.NotIpv6, Ipv6PacketReader.Read(bytes).Outcome);
    }

    [TestMethod]
    public void Read_PayloadLengthBeyondTheBytes_IsAMismatch()
    {
        var bytes = HandWrittenPacket();
        bytes[5] = 5;

        Assert.AreEqual(Ipv6ReadOutcome.PayloadLengthMismatch, Ipv6PacketReader.Read(bytes).Outcome);
    }

    [TestMethod]
    public void Read_FragmentHeader_IsNamed()
    {
        var bytes = HandWrittenPacket();
        bytes[6] = Ipv6NextHeaders.Fragment;

        Assert.AreEqual(Ipv6ReadOutcome.FragmentHeader, Ipv6PacketReader.Read(bytes).Outcome);
    }

    [TestMethod]
    public void Write_AHandWrittenPacket_GivesTheHandWrittenBytes()
    {
        var packet = new Ipv6Packet(Ipv6Wire.Client, Ipv6Wire.Tunnel, Ipv6NextHeaders.Udp, 64, new byte[] { 0x68, 0x69 });

        var bytes = Ipv6PacketWriter.Write(packet);

        CollectionAssert.AreEqual(HandWrittenPacket()[..42], bytes);
    }

    [TestMethod]
    public void Write_RefusesWhatItCannotWrite()
    {
        var ipv4 = IPAddress.Parse("10.77.0.1");

        Assert.ThrowsExactly<ArgumentNullException>(() => Ipv6PacketWriter.Write(null!));
        Assert.ThrowsExactly<ArgumentException>(() => Ipv6PacketWriter.Write(new Ipv6Packet(ipv4, Ipv6Wire.Tunnel, 17, 64, default)));
        Assert.ThrowsExactly<ArgumentException>(() => Ipv6PacketWriter.Write(new Ipv6Packet(Ipv6Wire.Client, ipv4, 17, 64, default)));
        Assert.ThrowsExactly<ArgumentException>(() => Ipv6PacketWriter.Write(new Ipv6Packet(Ipv6Wire.Client, Ipv6Wire.Tunnel, 17, 64, new byte[Ipv6PacketWriter.MaxPayloadLength + 1])));
    }

    [TestMethod]
    public void Write_ThenRead_GivesTheSamePacket()
    {
        var packet = new Ipv6Packet(Ipv6Wire.Tunnel, Ipv6Wire.Client, Ipv6NextHeaders.Tcp, 7, new byte[] { 1, 2, 3 });

        var read = Ipv6PacketReader.Read(Ipv6PacketWriter.Write(packet)).Packet!;

        Assert.AreEqual(packet.Source, read.Source);
        Assert.AreEqual(packet.Destination, read.Destination);
        Assert.AreEqual(packet.NextHeader, read.NextHeader);
        Assert.AreEqual(packet.HopLimit, read.HopLimit);
        CollectionAssert.AreEqual(packet.Payload.ToArray(), read.Payload.ToArray());
    }

    [TestMethod]
    public void AnswerEcho_RefusesAddressesOfTwoFamiliesAndNulls()
    {
        var message = Ipv6Wire.IcmpMessage(128);

        Assert.ThrowsExactly<ArgumentException>(() => Icmpv6Messages.AnswerEcho(message, IPAddress.Parse("10.77.0.2"), Ipv6Wire.Tunnel));
        Assert.ThrowsExactly<ArgumentNullException>(() => Icmpv6Messages.AnswerEcho(message, null!, Ipv6Wire.Tunnel));
        Assert.ThrowsExactly<ArgumentNullException>(() => Icmpv6Messages.AnswerEcho(message, Ipv6Wire.Client, null!));
    }
}
