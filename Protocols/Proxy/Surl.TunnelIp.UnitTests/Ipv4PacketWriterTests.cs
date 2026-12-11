using System.Net;

namespace Surl.TunnelIp;

[TestClass]
public sealed class Ipv4PacketWriterTests
{
    [TestMethod]
    public void Write_ThePacketOfTheHandWrittenUdpPacket_GivesItsBytes()
    {
        var packet = new Ipv4Packet(
            TunnelTestPackets.Client, TunnelTestPackets.Tunnel, Ipv4Protocols.Udp, 0x1234, 64,
            TunnelTestPackets.UdpPacket()[20..]);

        var bytes = Ipv4PacketWriter.Write(packet);

        CollectionAssert.AreEqual(TunnelTestPackets.UdpPacket(), bytes);
    }

    [TestMethod]
    public void Write_LargestPayload_ReadsBackWithItsLength()
    {
        var packet = new Ipv4Packet(
            TunnelTestPackets.Client, TunnelTestPackets.Tunnel, Ipv4Protocols.Tcp, 1, 64, new byte[Ipv4PacketWriter.MaxPayloadLength]);

        var read = Ipv4PacketReader.Read(Ipv4PacketWriter.Write(packet));

        Assert.AreEqual(Ipv4ReadOutcome.Accepted, read.Outcome);
        Assert.AreEqual(Ipv4PacketWriter.MaxPayloadLength, read.Packet!.Payload.Length);
    }

    [TestMethod]
    public void Write_PayloadOneByteTooLong_Throws()
    {
        var packet = new Ipv4Packet(
            TunnelTestPackets.Client, TunnelTestPackets.Tunnel, Ipv4Protocols.Tcp, 1, 64, new byte[Ipv4PacketWriter.MaxPayloadLength + 1]);

        Assert.ThrowsExactly<ArgumentException>(() => Ipv4PacketWriter.Write(packet));
    }

    [TestMethod]
    public void Write_Ipv6Source_Throws()
    {
        var packet = new Ipv4Packet(IPAddress.IPv6Loopback, TunnelTestPackets.Tunnel, Ipv4Protocols.Udp, 1, 64, Array.Empty<byte>());

        Assert.ThrowsExactly<ArgumentException>(() => Ipv4PacketWriter.Write(packet));
    }

    [TestMethod]
    public void Write_Ipv6Destination_Throws()
    {
        var packet = new Ipv4Packet(TunnelTestPackets.Client, IPAddress.IPv6Loopback, Ipv4Protocols.Udp, 1, 64, Array.Empty<byte>());

        Assert.ThrowsExactly<ArgumentException>(() => Ipv4PacketWriter.Write(packet));
    }

    [TestMethod]
    public void Write_NoPacket_Throws()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => Ipv4PacketWriter.Write(null!));
    }
}
