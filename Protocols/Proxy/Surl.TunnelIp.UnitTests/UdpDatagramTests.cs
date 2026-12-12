using System.Net;

namespace Surl.TunnelIp;

[TestClass]
public sealed class UdpDatagramTests
{
    private static byte[] HandWrittenDatagram() => TunnelTestPackets.UdpPacket()[20..];

    [TestMethod]
    public void Read_HandWrittenDatagram_GivesPortsAndPayload()
    {
        var result = UdpDatagramReader.Read(HandWrittenDatagram(), TunnelTestPackets.Client, TunnelTestPackets.Tunnel);

        Assert.AreEqual(UdpReadOutcome.Accepted, result.Outcome);
        Assert.AreEqual((ushort)40000, result.Datagram!.SourcePort);
        Assert.AreEqual((ushort)5353, result.Datagram.DestinationPort);
        CollectionAssert.AreEqual(new byte[] { 0x68, 0x69 }, result.Datagram.Payload.ToArray());
    }

    [TestMethod]
    public void Write_TheHandWrittenDatagram_GivesItsBytes()
    {
        var datagram = new UdpDatagram(40000, 5353, new byte[] { 0x68, 0x69 });

        var bytes = UdpDatagramWriter.Write(datagram, TunnelTestPackets.Client, TunnelTestPackets.Tunnel);

        CollectionAssert.AreEqual(HandWrittenDatagram(), bytes);
    }

    [TestMethod]
    public void Write_ChecksumThatSumsToZero_IsSentAsAllOnesAndReadsBack()
    {
        // The data 3a 14 makes the ones' complement sum 0xFFFF, so the computed checksum is 0 (RFC 768 sends 0xFFFF).
        var datagram = new UdpDatagram(40000, 5353, new byte[] { 0x3A, 0x14 });

        var bytes = UdpDatagramWriter.Write(datagram, TunnelTestPackets.Client, TunnelTestPackets.Tunnel);

        Assert.AreEqual((byte)0xFF, bytes[6]);
        Assert.AreEqual((byte)0xFF, bytes[7]);
        Assert.AreEqual(UdpReadOutcome.Accepted, UdpDatagramReader.Read(bytes, TunnelTestPackets.Client, TunnelTestPackets.Tunnel).Outcome);
    }

    [TestMethod]
    public void Read_ChecksumOfZero_MeansNoneWasComputedAndIsAccepted()
    {
        var bytes = HandWrittenDatagram();
        bytes[6] = 0;
        bytes[7] = 0;

        Assert.AreEqual(UdpReadOutcome.Accepted, UdpDatagramReader.Read(bytes, TunnelTestPackets.Client, TunnelTestPackets.Tunnel).Outcome);
    }

    [TestMethod]
    public void Read_WrongChecksum_IsBadChecksum()
    {
        var bytes = HandWrittenDatagram();
        bytes[7] ^= 0x01;

        Assert.AreEqual(UdpReadOutcome.BadChecksum, UdpDatagramReader.Read(bytes, TunnelTestPackets.Client, TunnelTestPackets.Tunnel).Outcome);
    }

    [TestMethod]
    public void Read_AddressesOtherThanTheSenderUsed_IsBadChecksum()
    {
        var result = UdpDatagramReader.Read(HandWrittenDatagram(), TunnelTestPackets.Tunnel, TunnelTestPackets.Client);

        Assert.AreEqual(UdpReadOutcome.Accepted, result.Outcome, "swapping the addresses leaves the pseudo-header sum unchanged");
        var other = UdpDatagramReader.Read(HandWrittenDatagram(), TunnelTestPackets.Client, IPAddress.Parse("10.77.0.9"));
        Assert.AreEqual(UdpReadOutcome.BadChecksum, other.Outcome);
    }

    [TestMethod]
    public void Read_FewerThanEightBytes_IsTruncated()
    {
        var result = UdpDatagramReader.Read(new byte[7], TunnelTestPackets.Client, TunnelTestPackets.Tunnel);

        Assert.AreEqual(UdpReadOutcome.Truncated, result.Outcome);
    }

    [TestMethod]
    [DataRow((byte)11)]
    [DataRow((byte)7)]
    public void Read_LengthFieldDifferentFromTheBytes_IsLengthMismatch(byte length)
    {
        var bytes = HandWrittenDatagram();
        bytes[5] = length;

        Assert.AreEqual(UdpReadOutcome.LengthMismatch, UdpDatagramReader.Read(bytes, TunnelTestPackets.Client, TunnelTestPackets.Tunnel).Outcome);
    }

    [TestMethod]
    public void Read_Ipv6SourceWithIpv4Destination_IsAddressesNotOneFamily()
    {
        var result = UdpDatagramReader.Read(HandWrittenDatagram(), IPAddress.IPv6Loopback, TunnelTestPackets.Tunnel);

        Assert.AreEqual(UdpReadOutcome.AddressesNotOneFamily, result.Outcome);
    }

    [TestMethod]
    public void Read_Ipv6DestinationWithIpv4Source_IsAddressesNotOneFamily()
    {
        var result = UdpDatagramReader.Read(HandWrittenDatagram(), TunnelTestPackets.Client, IPAddress.IPv6Loopback);

        Assert.AreEqual(UdpReadOutcome.AddressesNotOneFamily, result.Outcome);
    }

    [TestMethod]
    public void Write_Ipv6SourceWithIpv4Destination_Throws()
    {
        var datagram = new UdpDatagram(1, 2, Array.Empty<byte>());

        Assert.ThrowsExactly<ArgumentException>(() => UdpDatagramWriter.Write(datagram, IPAddress.IPv6Loopback, TunnelTestPackets.Tunnel));
    }

    [TestMethod]
    public void Write_Ipv6DestinationWithIpv4Source_Throws()
    {
        var datagram = new UdpDatagram(1, 2, Array.Empty<byte>());

        Assert.ThrowsExactly<ArgumentException>(() => UdpDatagramWriter.Write(datagram, TunnelTestPackets.Client, IPAddress.IPv6Loopback));
    }

    [TestMethod]
    public void Write_PayloadOneByteTooLong_Throws()
    {
        var datagram = new UdpDatagram(1, 2, new byte[UdpDatagramWriter.MaxPayloadLength + 1]);

        Assert.ThrowsExactly<ArgumentException>(() => UdpDatagramWriter.Write(datagram, TunnelTestPackets.Client, TunnelTestPackets.Tunnel));
    }

    [TestMethod]
    public void Write_NoDatagram_Throws()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => UdpDatagramWriter.Write(null!, TunnelTestPackets.Client, TunnelTestPackets.Tunnel));
    }
}
