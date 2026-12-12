using System.Net;

namespace Surl.TunnelIp;

[TestClass]
public sealed class TcpSegmentWriterTests
{
    [TestMethod]
    public void Write_ASynAck_GivesTheBytesOfRfc9293Section35()
    {
        var segment = new TcpSegment(80, 40000, 0x1000, 1001, TcpFlags.Syn | TcpFlags.Ack, 65535, 1380, default);

        var bytes = TcpSegmentWriter.Write(segment, TunnelTestPackets.Tunnel, TunnelTestPackets.Client);

        byte[] expected =
        [
            0x00, 0x50,             // source port 80
            0x9C, 0x40,             // destination port 40000
            0x00, 0x00, 0x10, 0x00, // sequence number 4096
            0x00, 0x00, 0x03, 0xE9, // acknowledgement number 1001
            0x60,                   // data offset 6 words
            0x12,                   // flags: SYN and ACK
            0xFF, 0xFF,             // window 65535
            0xD3, 0x50,             // checksum summed by hand
            0x00, 0x00,             // urgent pointer 0
            0x02, 0x04, 0x05, 0x64, // MSS option, 1380
        ];
        CollectionAssert.AreEqual(expected, bytes);
    }

    [TestMethod]
    public void Write_DataWithAnAck_GivesTheBytesWithoutOptions()
    {
        var segment = new TcpSegment(40000, 80, 1001, 0x1001, TcpFlags.Psh | TcpFlags.Ack, 65535, null, new byte[] { 0x68, 0x69 });

        var bytes = TcpSegmentWriter.Write(segment, TunnelTestPackets.Client, TunnelTestPackets.Tunnel);

        byte[] expected =
        [
            0x9C, 0x40,             // source port 40000
            0x00, 0x50,             // destination port 80
            0x00, 0x00, 0x03, 0xE9, // sequence number 1001
            0x00, 0x00, 0x10, 0x01, // acknowledgement number 4097
            0x50,                   // data offset 5 words
            0x18,                   // flags: PSH and ACK
            0xFF, 0xFF,             // window 65535
            0x82, 0x4A,             // checksum summed by hand
            0x00, 0x00,             // urgent pointer 0
            0x68, 0x69,             // data "hi"
        ];
        CollectionAssert.AreEqual(expected, bytes);
    }

    [TestMethod]
    public void Write_ThenRead_GivesTheSameSegment()
    {
        var segment = new TcpSegment(1, 2, uint.MaxValue, 3, TcpFlags.Fin | TcpFlags.Ack, 9, 536, new byte[] { 1, 2, 3 });

        var bytes = TcpSegmentWriter.Write(segment, TunnelTestPackets.Tunnel, TunnelTestPackets.Client);
        var read = TcpSegmentReader.Read(bytes, TunnelTestPackets.Tunnel, TunnelTestPackets.Client).Segment!;

        Assert.AreEqual(segment.Sequence, read.Sequence);
        Assert.AreEqual(segment.Flags, read.Flags);
        Assert.AreEqual(segment.MaxSegmentSize, read.MaxSegmentSize);
        CollectionAssert.AreEqual(new byte[] { 1, 2, 3 }, read.Payload.ToArray());
    }

    [TestMethod]
    public void Write_ANullSegment_Throws()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => TcpSegmentWriter.Write(null!, TunnelTestPackets.Tunnel, TunnelTestPackets.Client));
    }

    [TestMethod]
    public void Write_ATooLongPayload_Throws()
    {
        var segment = new TcpSegment(1, 2, 0, 0, TcpFlags.Ack, 0, null, new byte[TcpSegmentWriter.MaxPayloadLength + 1]);

        Assert.ThrowsExactly<ArgumentException>(() => TcpSegmentWriter.Write(segment, TunnelTestPackets.Tunnel, TunnelTestPackets.Client));
    }

    [TestMethod]
    public void Write_AnIpv6SourceWithIpv4Destination_Throws()
    {
        var segment = new TcpSegment(1, 2, 0, 0, TcpFlags.Ack, 0, null, default);

        Assert.ThrowsExactly<ArgumentException>(() => TcpSegmentWriter.Write(segment, IPAddress.IPv6Loopback, TunnelTestPackets.Client));
    }
}
