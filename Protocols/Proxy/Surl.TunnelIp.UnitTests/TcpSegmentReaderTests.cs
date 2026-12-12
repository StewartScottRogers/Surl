using System.Net;

namespace Surl.TunnelIp;

[TestClass]
public sealed class TcpSegmentReaderTests
{
    /// <summary>The SYN of RFC 9293 section 3.5 from 10.77.0.2:40000 to 10.77.0.1:80, written field by field; the checksum was summed by hand.</summary>
    private static byte[] Syn() =>
    [
        0x9C, 0x40,             // source port 40000
        0x00, 0x50,             // destination port 80
        0x00, 0x00, 0x03, 0xE8, // sequence number 1000
        0x00, 0x00, 0x00, 0x00, // acknowledgement number 0 (unused without ACK)
        0x60,                   // data offset 6 words (24 bytes), reserved 0
        0x02,                   // flags: SYN
        0xFF, 0xFF,             // window 65535
        0xE3, 0x11,             // checksum over pseudo-header, header, options
        0x00, 0x00,             // urgent pointer 0
        0x02, 0x04, 0x05, 0xB4, // option kind 2 (MSS), length 4, value 1460
    ];

    [TestMethod]
    public void Read_ASyn_GivesEveryField()
    {
        var result = TcpSegmentReader.Read(Syn(), TunnelTestPackets.Client, TunnelTestPackets.Tunnel);

        Assert.AreEqual(TcpReadOutcome.Accepted, result.Outcome);
        var segment = result.Segment!;
        Assert.AreEqual((ushort)40000, segment.SourcePort);
        Assert.AreEqual((ushort)80, segment.DestinationPort);
        Assert.AreEqual(1000u, segment.Sequence);
        Assert.AreEqual(0u, segment.Acknowledgement);
        Assert.AreEqual(TcpFlags.Syn, segment.Flags);
        Assert.AreEqual((ushort)65535, segment.Window);
        Assert.AreEqual((ushort)1460, segment.MaxSegmentSize);
        Assert.AreEqual(1, segment.SequenceLength);
        Assert.AreEqual(0, segment.Payload.Length);
    }

    [TestMethod]
    public void Read_FlagBitsAboveUrgent_AreDroppedAndPayloadIsKept()
    {
        byte[] bytes =
        [
            0x9C, 0x40,             // source port 40000
            0x00, 0x50,             // destination port 80
            0x00, 0x00, 0x00, 0x01, // sequence number 1
            0x00, 0x00, 0x00, 0x02, // acknowledgement number 2
            0x50,                   // data offset 5 words, no options
            0xD1,                   // flags: CWR, ECE (both ignored), ACK, FIN
            0x01, 0x00,             // window 256
            0x00, 0x00,             // checksum, filled in below
            0x00, 0x00,             // urgent pointer 0
            0x68,                   // data "h"
        ];
        var sum = TcpWire.TcpChecksum(TunnelTestPackets.Client, TunnelTestPackets.Tunnel, bytes);
        bytes[16] = (byte)(sum >> 8);
        bytes[17] = (byte)sum;

        var result = TcpSegmentReader.Read(bytes, TunnelTestPackets.Client, TunnelTestPackets.Tunnel);

        Assert.AreEqual(TcpFlags.Ack | TcpFlags.Fin, result.Segment!.Flags);
        Assert.IsNull(result.Segment.MaxSegmentSize);
        Assert.AreEqual(2, result.Segment.SequenceLength);
        CollectionAssert.AreEqual(new byte[] { 0x68 }, result.Segment.Payload.ToArray());
    }

    [TestMethod]
    public void Read_FewerThanTwentyBytes_IsTruncated()
    {
        var result = TcpSegmentReader.Read(Syn().AsSpan(0, 19), TunnelTestPackets.Client, TunnelTestPackets.Tunnel);

        Assert.AreEqual(TcpReadOutcome.Truncated, result.Outcome);
        Assert.IsNull(result.Segment);
    }

    [TestMethod]
    [DataRow((byte)0x40)] // data offset 4 words, under the 5-word minimum
    [DataRow((byte)0x70)] // data offset 7 words = 28 bytes, past the 24 bytes given
    public void Read_DataOffsetOutOfRange_IsInvalid(byte offsetByte)
    {
        var bytes = Syn();
        bytes[12] = offsetByte;

        var result = TcpSegmentReader.Read(bytes, TunnelTestPackets.Client, TunnelTestPackets.Tunnel);

        Assert.AreEqual(TcpReadOutcome.InvalidDataOffset, result.Outcome);
    }

    [TestMethod]
    public void Read_AnIpv6SourceWithAnIpv4Destination_IsAddressesNotOneFamily()
    {
        var result = TcpSegmentReader.Read(Syn(), IPAddress.IPv6Loopback, TunnelTestPackets.Tunnel);

        Assert.AreEqual(TcpReadOutcome.AddressesNotOneFamily, result.Outcome);
    }

    [TestMethod]
    public void Read_ChangedByte_IsABadChecksum()
    {
        var bytes = Syn();
        bytes[7] ^= 0x01;

        var result = TcpSegmentReader.Read(bytes, TunnelTestPackets.Client, TunnelTestPackets.Tunnel);

        Assert.AreEqual(TcpReadOutcome.BadChecksum, result.Outcome);
    }

    [TestMethod]
    public void Read_AddressesOfAnotherPair_AreABadChecksum()
    {
        var result = TcpSegmentReader.Read(Syn(), TunnelTestPackets.Client, IPAddress.Parse("10.77.0.9"));

        Assert.AreEqual(TcpReadOutcome.BadChecksum, result.Outcome);
    }

    private static TcpReadOutcome ReadWithOptions(params byte[] options)
    {
        var padded = options.Concat(new byte[(4 - (options.Length % 4)) % 4]).ToArray();
        byte[] header =
        [
            0x9C, 0x40, 0x00, 0x50, // ports 40000 and 80
            0x00, 0x00, 0x00, 0x01, // sequence number 1
            0x00, 0x00, 0x00, 0x00, // acknowledgement number 0
            (byte)((5 + (padded.Length / 4)) << 4), // data offset: 5 words plus the options
            0x02,                   // flags: SYN
            0x00, 0x10,             // window 16
            0x00, 0x00,             // checksum, filled in below
            0x00, 0x00,             // urgent pointer 0
        ];
        byte[] bytes = [.. header, .. padded];
        var sum = TcpWire.TcpChecksum(TunnelTestPackets.Client, TunnelTestPackets.Tunnel, bytes);
        bytes[16] = (byte)(sum >> 8);
        bytes[17] = (byte)sum;
        return TcpSegmentReader.Read(bytes, TunnelTestPackets.Client, TunnelTestPackets.Tunnel).Outcome;
    }

    [TestMethod]
    public void Read_OptionsThatAreWellFormed_AreAccepted()
    {
        Assert.AreEqual(TcpReadOutcome.Accepted, ReadWithOptions(1, 1, 3, 3, 7, 0)); // two no-operations, window scale kind 3 (skipped by length), end of list
        Assert.AreEqual(TcpReadOutcome.Accepted, ReadWithOptions(0, 2, 4, 5, 0xB4)); // end of list first: what follows is never read
        Assert.AreEqual(TcpReadOutcome.Accepted, ReadWithOptions(1, 1, 1, 1)); // only no-operations to the end
    }

    [TestMethod]
    public void Read_MssOptionOfLengthThree_IsMalformed()
    {
        Assert.AreEqual(TcpReadOutcome.MalformedOption, ReadWithOptions(2, 3, 5, 1));
    }

    [TestMethod]
    public void Read_OptionWithLengthUnderTwo_IsMalformed()
    {
        Assert.AreEqual(TcpReadOutcome.MalformedOption, ReadWithOptions(8, 1, 1, 1));
    }

    [TestMethod]
    public void Read_OptionThatRunsPastTheOptions_IsMalformed()
    {
        Assert.AreEqual(TcpReadOutcome.MalformedOption, ReadWithOptions(8, 10, 1, 1));
    }

    [TestMethod]
    public void Read_OptionKindWithNoLengthByte_IsMalformed()
    {
        Assert.AreEqual(TcpReadOutcome.MalformedOption, ReadWithOptions(1, 1, 1, 8));
    }
}
