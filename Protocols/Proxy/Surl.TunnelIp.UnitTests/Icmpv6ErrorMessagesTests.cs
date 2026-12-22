using System.Net;

namespace Surl.TunnelIp;

/// <summary>The ICMPv6 error messages of RFC 4443 section 3, byte by byte, with the checksum over the pseudo-header of RFC 8200 section 8.1.</summary>
[TestClass]
public sealed class Icmpv6ErrorMessagesTests
{
    private static readonly IPAddress Requester = IPAddress.Parse("fd78::2");
    private static readonly IPAddress Self = IPAddress.Parse("fd78::1");

    private static byte[] OffendingPacket() => [0x60, 0, 0, 0, 0, 4, 17, 64, .. new byte[15], 2, .. new byte[15], 1, 0xDE, 0xAD, 0xBE, 0xEF];

    [TestMethod]
    public void WriteDestinationUnreachable_AdministrativelyProhibited_IsType1Code1QuotingThePacket()
    {
        var message = Icmpv6Messages.WriteDestinationUnreachable(Icmpv6Messages.AdministrativelyProhibitedCode, OffendingPacket(), Requester, Self);

        Assert.AreEqual((1, 1), (message[0], message[1]));
        Assert.AreEqual("00000000", Convert.ToHexString(message[4..8]), "The unused field is zero.");
        CollectionAssert.AreEqual(OffendingPacket(), message[8..]);
        Assert.AreEqual(0, VerifyChecksum(message), "The checksum over the pseudo-header holds.");
    }

    [TestMethod]
    public void WriteDestinationUnreachable_AddressUnreachable_IsCode3()
    {
        var message = Icmpv6Messages.WriteDestinationUnreachable(Icmpv6Messages.AddressUnreachableCode, OffendingPacket(), Requester, Self);

        Assert.AreEqual((1, 3), (message[0], message[1]));
        Assert.AreEqual(0, VerifyChecksum(message));
    }

    [TestMethod]
    public void WritePortUnreachable_IsDestinationUnreachableCode4()
    {
        var message = Icmpv6Messages.WritePortUnreachable(OffendingPacket(), Requester, Self);

        Assert.AreEqual((1, 4), (message[0], message[1]));
    }

    [TestMethod]
    public void WriteHopLimitExceeded_IsType3Code0()
    {
        var message = Icmpv6Messages.WriteHopLimitExceeded(OffendingPacket(), Requester, Self);

        Assert.AreEqual((3, 0), (message[0], message[1]));
        Assert.AreEqual("00000000", Convert.ToHexString(message[4..8]), "The unused field is zero.");
        Assert.AreEqual(0, VerifyChecksum(message));
    }

    [TestMethod]
    public void WriteUnrecognizedNextHeader_IsType4Code1WithThePointer()
    {
        var message = Icmpv6Messages.WriteUnrecognizedNextHeader(6, OffendingPacket(), Requester, Self);

        Assert.AreEqual((4, 1), (message[0], message[1]));
        Assert.AreEqual("00000006", Convert.ToHexString(message[4..8]));
        Assert.AreEqual(0, VerifyChecksum(message));
    }

    [TestMethod]
    public void WriteDestinationUnreachable_APacketLongerThanTheMinimumMtu_IsQuotedUpToTheMtu()
    {
        var message = Icmpv6Messages.WriteDestinationUnreachable(1, new byte[3000], Requester, Self);

        Assert.AreEqual(1280 - 40, message.Length, "RFC 4443 section 2.4 (c): the error packet, with its 40-byte header, is at most 1280 bytes.");
    }

    // Sums the message and the pseudo-header of RFC 8200 section 8.1 (source, destination, length, next header 58); valid bytes give 0.
    private static ushort VerifyChecksum(byte[] message)
    {
        byte[] pseudoHeader = [.. Self.GetAddressBytes(), .. Requester.GetAddressBytes(), 0, 0, (byte)(message.Length >> 8), (byte)message.Length, 0, 0, 0, 58];
        byte[] all = [.. pseudoHeader, .. message];
        uint sum = 0;
        for (var index = 0; index < all.Length; index += 2)
        {
            sum += (uint)((all[index] << 8) | (index + 1 < all.Length ? all[index + 1] : 0));
        }

        while (sum >> 16 != 0)
        {
            sum = (sum & 0xFFFF) + (sum >> 16);
        }

        return (ushort)~sum;
    }
}
