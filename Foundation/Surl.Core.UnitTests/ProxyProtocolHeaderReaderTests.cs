using System.Buffers.Binary;
using System.Net;
using System.Text;
using Surl.Protocol.Abstractions;

namespace Surl.Core;

[TestClass]
public sealed class ProxyProtocolHeaderReaderTests
{
    private static readonly byte[] Version2Signature = "\r\n\r\n\0\r\nQUIT\n"u8.ToArray();

    // The lines pinned upstream curl 8.21.0 sent, recorded in ADR-0239.
    [TestMethod]
    [DataRow("PROXY TCP4 127.0.0.1 127.0.0.1 64599 18219\r\n", "127.0.0.1:64599", "127.0.0.1:18219", DisplayName = "--haproxy-protocol over IPv4")]
    [DataRow("PROXY TCP6 ::1 ::1 64605 18219\r\n", "[::1]:64605", "[::1]:18219", DisplayName = "--haproxy-protocol over IPv6")]
    [DataRow("PROXY TCP4 192.0.2.1 192.0.2.1 64601 18219\r\n", "192.0.2.1:64601", "192.0.2.1:18219", DisplayName = "--haproxy-clientip 192.0.2.1")]
    [DataRow("PROXY TCP6 2001:db8::1 2001:db8::1 64602 18219\r\n", "[2001:db8::1]:64602", "[2001:db8::1]:18219", DisplayName = "--haproxy-clientip 2001:db8::1")]
    [DataRow("PROXY TCP4 0.0.0.0 255.255.255.255 0 65535\r\n", "0.0.0.0:0", "255.255.255.255:65535", DisplayName = "lowest and highest values")]
    public async Task ReadAsync_Version1WithAddresses_ReturnsThem(string line, string source, string destination)
    {
        var reading = await ReadAsync(Ascii(line));

        AssertHeader(reading, 1, source, destination);
    }

    [TestMethod]
    [DataRow("PROXY UNKNOWN\r\n", DisplayName = "curl over a Unix socket")]
    [DataRow("PROXY UNKNOWN ffff::1 ffff::1 65535 65535\r\n", DisplayName = "with fields to ignore")]
    [DataRow("PROXY UNKNOWN \r stray\n bytes\r\n", DisplayName = "with a lone CR and LF to ignore")]
    public async Task ReadAsync_Version1Unknown_ReturnsNoAddresses(string line)
    {
        var reading = await ReadAsync(Ascii(line));

        AssertHeader(reading, 1, null, null);
    }

    [TestMethod]
    public async Task ReadAsync_Version1OfExactly107Bytes_IsRead()
    {
        var line = "PROXY UNKNOWN " + new string('a', 91) + "\r\n";

        var reading = await ReadAsync(Ascii(line));

        Assert.AreEqual(107, line.Length);
        AssertHeader(reading, 1, null, null);
    }

    [TestMethod]
    [DataRow("PROXY TCP6 not-an-address not-an-address 64603 18219\r\n", DisplayName = "curl --haproxy-clientip not-an-address")]
    [DataRow("PROXY UDP4 127.0.0.1 127.0.0.1 1 2\r\n", DisplayName = "unknown protocol")]
    [DataRow("PROXY UNKNOWNX\r\n", DisplayName = "UNKNOWN run together")]
    [DataRow("PROXY \r\n", DisplayName = "no protocol")]
    [DataRow("PROXY TCP4 127.0.0.1 127.0.0.1 1\r\n", DisplayName = "a port missing")]
    [DataRow("PROXY TCP4 127.0.0.1 127.0.0.1 1 2 3\r\n", DisplayName = "a field too many")]
    [DataRow("PROXY TCP4  127.0.0.1 127.0.0.1 1 2\r\n", DisplayName = "two spaces")]
    [DataRow("PROXY TCP4 127.0.0.1 127.0.0.1 1 2 \r\n", DisplayName = "trailing space")]
    [DataRow("PROXY TCP4 127.0.0 127.0.0.1 1 2\r\n", DisplayName = "three numbers")]
    [DataRow("PROXY TCP4 127.0.0.1.1 127.0.0.1 1 2\r\n", DisplayName = "five numbers")]
    [DataRow("PROXY TCP4 127.0.0.256 127.0.0.1 1 2\r\n", DisplayName = "number over 255")]
    [DataRow("PROXY TCP4 127.0.0.01 127.0.0.1 1 2\r\n", DisplayName = "leading zero")]
    [DataRow("PROXY TCP4 127.0..1 127.0.0.1 1 2\r\n", DisplayName = "empty number")]
    [DataRow("PROXY TCP4 127.0.0.+1 127.0.0.1 1 2\r\n", DisplayName = "signed number")]
    [DataRow("PROXY TCP4 127.0.0.1000 127.0.0.1 1 2\r\n", DisplayName = "four digit number")]
    [DataRow("PROXY TCP4 127.0.0.1 ::1 1 2\r\n", DisplayName = "destination of the other family")]
    [DataRow("PROXY TCP4 ::1 127.0.0.1 1 2\r\n", DisplayName = "source of the other family")]
    [DataRow("PROXY TCP6 ::1 127.0.0.1 1 2\r\n", DisplayName = "IPv4 destination for TCP6")]
    [DataRow("PROXY TCP6 fe80::1%1 ::1 1 2\r\n", DisplayName = "zone")]
    [DataRow("PROXY TCP6 [::1] ::1 1 2\r\n", DisplayName = "brackets")]
    [DataRow("PROXY TCP6 ::::: ::1 1 2\r\n", DisplayName = "not an IPv6 address")]
    [DataRow("PROXY TCP4 127.0.0.1 127.0.0.1 65536 2\r\n", DisplayName = "port over 65535")]
    [DataRow("PROXY TCP4 127.0.0.1 127.0.0.1 100000 2\r\n", DisplayName = "six digit port")]
    [DataRow("PROXY TCP4 127.0.0.1 127.0.0.1 01 2\r\n", DisplayName = "port with a leading zero")]
    [DataRow("PROXY TCP4 127.0.0.1 127.0.0.1 1 +2\r\n", DisplayName = "signed port")]
    [DataRow("PROXY TCP4 127.0.0.1 127.0.0.1 1 \r\n", DisplayName = "empty port")]
    [DataRow("PROXY TCP4 127.0.0.1 127.0.0.1 1 2\n", DisplayName = "LF alone, then a close")]
    public async Task ReadAsync_MalformedVersion1_IsRefusedAsMalformed(string line)
    {
        var reading = await ReadAsync(Ascii(line));

        AssertRefused(reading, "proxy-header-malformed");
    }

    [TestMethod]
    public async Task ReadAsync_Version1LineOverLong_IsRefusedWithoutReadingPastByte107()
    {
        // curl 8.21.0 sends --haproxy-clientip unchecked, however long (ADR-0239).
        var clientIp = new string('a', 120);
        var connection = Connection(Ascii($"PROXY TCP6 {clientIp} {clientIp} 64604 18219\r\n"));

        var reading = await ProxyProtocolHeaderReader.ReadAsync(connection, CancellationToken.None);
        var next = new byte[512];
        var count = await connection.ReadAsync(next, CancellationToken.None);

        AssertRefused(reading, "proxy-header-malformed");
        Assert.AreEqual(11 + 120 + 1 + 120 + 14 - 107, count);
    }

    [TestMethod]
    [DataRow("PROXY UNKNOWN", 93, DisplayName = "CR as byte 107")]
    [DataRow("PROXY UNKNOWN", 95, DisplayName = "no CRLF at all")]
    public async Task ReadAsync_Version1NotEndedWithin107Bytes_IsRefused(string start, int padding)
    {
        var reading = await ReadAsync(Ascii(start + new string('a', padding) + "\r\n"));

        AssertRefused(reading, "proxy-header-malformed");
    }

    [TestMethod]
    [DataRow("", "proxy-header-missing", DisplayName = "closed before any byte")]
    [DataRow("GET / HTTP/1.1\r\n\r\n", "proxy-header-missing", DisplayName = "an HTTP request")]
    [DataRow("PROXX UNKNOWN\r\n", "proxy-header-missing", DisplayName = "near the version 1 signature")]
    [DataRow("\r\n\r\n\0\r\nQUIX\n", "proxy-header-missing", DisplayName = "near the version 2 signature")]
    [DataRow("\u0016\u0003\u0001", "proxy-header-missing", DisplayName = "a TLS ClientHello")]
    [DataRow("PRO", "proxy-header-malformed", DisplayName = "cut off in the version 1 signature")]
    [DataRow("PROXY TCP4 127.0.0.1 127.0", "proxy-header-malformed", DisplayName = "cut off in an address")]
    [DataRow("PROXY UNKNOWN\r", "proxy-header-malformed", DisplayName = "cut off before the LF")]
    [DataRow("\r\n\r\n\0\r", "proxy-header-malformed", DisplayName = "cut off in the version 2 signature")]
    public async Task ReadAsync_NoHeaderOrCutOff_IsRefused(string bytes, string reason)
    {
        var reading = await ReadAsync(Ascii(bytes));

        AssertRefused(reading, reason);
    }

    [TestMethod]
    public async Task ReadAsync_Version2ProxyIpv4_ReturnsTheAddresses()
    {
        var reading = await ReadAsync(Version2(0x21, 0x11, Ipv4Block));

        AssertHeader(reading, 2, "192.0.2.1:51000", "198.51.100.2:443");
    }

    [TestMethod]
    public async Task ReadAsync_Version2ProxyIpv6_ReturnsTheAddresses()
    {
        var reading = await ReadAsync(Version2(0x21, 0x21, Ipv6Block));

        AssertHeader(reading, 2, "[2001:db8::1]:51000", "[2001:db8::2]:443");
    }

    [TestMethod]
    public async Task ReadAsync_Version2WithTlvs_SkipsThem()
    {
        byte[] tlvs = [0x04, 0x00, 0x03, 1, 2, 3, 0x03, 0x00, 0x04, 9, 9, 9, 9];
        var connection = Connection([.. Version2(0x21, 0x11, [.. Ipv4Block, .. tlvs]), .. "after"u8]);

        var reading = await ProxyProtocolHeaderReader.ReadAsync(connection, CancellationToken.None);

        AssertHeader(reading, 2, "192.0.2.1:51000", "198.51.100.2:443");
        Assert.AreEqual("after", await NextAsync(connection));
    }

    [TestMethod]
    [DataRow(0x20, 0x00, 0, DisplayName = "LOCAL, unspecified")]
    [DataRow(0x20, 0x11, 12, DisplayName = "LOCAL with an address block to ignore")]
    [DataRow(0x20, 0x77, 3, DisplayName = "LOCAL with a family nothing names")]
    [DataRow(0x21, 0x00, 0, DisplayName = "PROXY, unspecified")]
    [DataRow(0x21, 0x12, 12, DisplayName = "PROXY, UDP over IPv4")]
    [DataRow(0x21, 0x22, 36, DisplayName = "PROXY, UDP over IPv6")]
    [DataRow(0x21, 0x31, 216, DisplayName = "PROXY, Unix stream")]
    [DataRow(0x21, 0x32, 216, DisplayName = "PROXY, Unix datagram")]
    [DataRow(0x21, 0x00, 4096, DisplayName = "the longest block allowed")]
    public async Task ReadAsync_Version2WithNoAddressToTake_ReturnsNoneAndConsumesTheBlock(
        int versionAndCommand, int family, int length)
    {
        var connection = Connection([.. Version2((byte)versionAndCommand, (byte)family, new byte[length]), .. "after"u8]);

        var reading = await ProxyProtocolHeaderReader.ReadAsync(connection, CancellationToken.None);

        AssertHeader(reading, 2, null, null);
        Assert.AreEqual("after", await NextAsync(connection));
    }

    [TestMethod]
    [DataRow(0x11, 0x11, 12, DisplayName = "version 1 in the binary form")]
    [DataRow(0x31, 0x11, 12, DisplayName = "version 3")]
    [DataRow(0x22, 0x11, 12, DisplayName = "command 2")]
    [DataRow(0x21, 0x10, 12, DisplayName = "IPv4 with no protocol")]
    [DataRow(0x21, 0x41, 12, DisplayName = "family 4")]
    [DataRow(0x21, 0x11, 11, DisplayName = "IPv4 block too short")]
    [DataRow(0x21, 0x21, 35, DisplayName = "IPv6 block too short")]
    [DataRow(0x21, 0x00, 4097, DisplayName = "length over 4096")]
    [DataRow(0x20, 0x00, 65535, DisplayName = "the largest length the field holds")]
    public async Task ReadAsync_MalformedVersion2_IsRefusedAsMalformed(int versionAndCommand, int family, int length)
    {
        var reading = await ReadAsync(Version2((byte)versionAndCommand, (byte)family, new byte[length]));

        AssertRefused(reading, "proxy-header-malformed");
    }

    [TestMethod]
    [DataRow(13, DisplayName = "after the version byte")]
    [DataRow(15, DisplayName = "inside the length")]
    [DataRow(16, DisplayName = "before the block")]
    [DataRow(27, DisplayName = "one byte short")]
    public async Task ReadAsync_Version2CutOff_IsRefusedAsMalformed(int length)
    {
        var reading = await ReadAsync(Version2(0x21, 0x11, Ipv4Block)[..length]);

        AssertRefused(reading, "proxy-header-malformed");
    }

    [TestMethod]
    [DataRow(false, DisplayName = "version 1")]
    [DataRow(true, DisplayName = "version 2")]
    public async Task ReadAsync_HeaderAndMoreInOneSegment_LeavesEveryFollowingByte(bool binary)
    {
        var header = binary ? Version2(0x21, 0x11, Ipv4Block) : Ascii("PROXY UNKNOWN\r\n");
        var connection = Connection([.. header, .. "\r\nEHLO client\r\n"u8]);

        var reading = await ProxyProtocolHeaderReader.ReadAsync(connection, CancellationToken.None);

        Assert.IsNotNull(reading.Header);
        Assert.AreEqual("\r\nEHLO client\r\n", await NextAsync(connection));
    }

    [TestMethod]
    [DataRow(false, DisplayName = "version 1")]
    [DataRow(true, DisplayName = "version 2")]
    public async Task ReadAsync_HeaderOneByteAtATime_IsRead(bool binary)
    {
        var header = binary ? Version2(0x21, 0x11, Ipv4Block) : Ascii("PROXY TCP4 192.0.2.1 198.51.100.2 51000 443\r\n");
        var connection = new InMemoryConnection(header.Select(value => (ReadOnlyMemory<byte>)new[] { value }));

        var reading = await ProxyProtocolHeaderReader.ReadAsync(connection, CancellationToken.None);

        AssertHeader(reading, binary ? 2 : 1, "192.0.2.1:51000", "198.51.100.2:443");
    }

    [TestMethod]
    public async Task ReadAsync_Cancelled_ThrowsForTheCallerToTime()
    {
        var connection = new InMemoryConnection([Ascii("PROXY ")], peerHalfClosesWhenExhausted: false);
        using var cancellation = new CancellationTokenSource();

        var reading = ProxyProtocolHeaderReader.ReadAsync(connection, cancellation.Token).AsTask();
        await cancellation.CancelAsync();

        await Assert.ThrowsAsync<OperationCanceledException>(() => reading);
    }

    [TestMethod]
    public async Task ReadAsync_NoConnection_Throws()
    {
        await Assert.ThrowsExactlyAsync<ArgumentNullException>(
            async () => await ProxyProtocolHeaderReader.ReadAsync(null!, CancellationToken.None));
    }

    private static byte[] Ipv4Block
    {
        get
        {
            var block = new byte[12];
            IPAddress.Parse("192.0.2.1").GetAddressBytes().CopyTo(block, 0);
            IPAddress.Parse("198.51.100.2").GetAddressBytes().CopyTo(block, 4);
            BinaryPrimitives.WriteUInt16BigEndian(block.AsSpan(8), 51000);
            BinaryPrimitives.WriteUInt16BigEndian(block.AsSpan(10), 443);
            return block;
        }
    }

    private static byte[] Ipv6Block
    {
        get
        {
            var block = new byte[36];
            IPAddress.Parse("2001:db8::1").GetAddressBytes().CopyTo(block, 0);
            IPAddress.Parse("2001:db8::2").GetAddressBytes().CopyTo(block, 16);
            BinaryPrimitives.WriteUInt16BigEndian(block.AsSpan(32), 51000);
            BinaryPrimitives.WriteUInt16BigEndian(block.AsSpan(34), 443);
            return block;
        }
    }

    private static byte[] Version2(byte versionAndCommand, byte family, byte[] block)
    {
        var length = new byte[2];
        BinaryPrimitives.WriteUInt16BigEndian(length, (ushort)block.Length);
        return [.. Version2Signature, versionAndCommand, family, .. length, .. block];
    }

    private static byte[] Ascii(string text) => Encoding.Latin1.GetBytes(text);

    private static InMemoryConnection Connection(byte[] segment) => new([segment]);

    private static ValueTask<ProxyProtocolHeaderReading> ReadAsync(byte[] segment) =>
        ProxyProtocolHeaderReader.ReadAsync(Connection(segment), CancellationToken.None);

    private static async Task<string> NextAsync(InMemoryConnection connection)
    {
        var next = new byte[512];
        var count = await connection.ReadAsync(next, CancellationToken.None);
        return Encoding.Latin1.GetString(next, 0, count);
    }

    private static void AssertHeader(ProxyProtocolHeaderReading reading, int version, string? source, string? destination)
    {
        Assert.IsNull(reading.RefusalReason);
        Assert.IsNotNull(reading.Header);
        Assert.AreEqual(version, reading.Header.Version);
        Assert.AreEqual(source, reading.Header.Source?.ToString());
        Assert.AreEqual(destination, reading.Header.Destination?.ToString());
    }

    private static void AssertRefused(ProxyProtocolHeaderReading reading, string reason)
    {
        Assert.IsNull(reading.Header);
        Assert.AreEqual(reason, reading.RefusalReason);
    }
}
