namespace Surl.TunnelIp;

[TestClass]
public sealed class IcmpMessagesTests
{
    [TestMethod]
    public void AnswerEcho_EchoRequest_GivesTheEchoReply()
    {
        var answer = IcmpMessages.AnswerEcho(TunnelTestPackets.EchoRequestMessage());

        Assert.AreEqual(IcmpEchoOutcome.EchoReply, answer.Outcome);
        CollectionAssert.AreEqual(TunnelTestPackets.EchoReplyMessage(), answer.Reply);
    }

    [TestMethod]
    public void AnswerEcho_FewerThanEightBytes_IsTruncated()
    {
        Assert.AreEqual(IcmpEchoOutcome.Truncated, IcmpMessages.AnswerEcho(new byte[7]).Outcome);
    }

    [TestMethod]
    public void AnswerEcho_WrongChecksum_IsBadChecksum()
    {
        var message = TunnelTestPackets.EchoRequestMessage();
        message[3] ^= 0x01;

        Assert.AreEqual(IcmpEchoOutcome.BadChecksum, IcmpMessages.AnswerEcho(message).Outcome);
    }

    [TestMethod]
    public void AnswerEcho_EchoReplyArrivingAsRequest_IsNotAnEchoRequest()
    {
        Assert.AreEqual(IcmpEchoOutcome.NotAnEchoRequest, IcmpMessages.AnswerEcho(TunnelTestPackets.EchoReplyMessage()).Outcome);
    }

    [TestMethod]
    public void AnswerEcho_EchoRequestWithCodeOne_IsNotAnEchoRequest()
    {
        // Type 8, code 1: the checksum field becomes 0x969A - 0x0001 = 0x9699 in ones' complement terms.
        byte[] message = [0x08, 0x01, 0x96, 0x99, 0x00, 0x01, 0x00, 0x02, 0x61, 0x62];

        Assert.AreEqual(IcmpEchoOutcome.NotAnEchoRequest, IcmpMessages.AnswerEcho(message).Outcome);
    }

    [TestMethod]
    public void WritePortUnreachable_UdpPacket_QuotesTheHeaderAndTheFirstEightPayloadBytes()
    {
        var message = IcmpMessages.WritePortUnreachable(TunnelTestPackets.UdpPacket());

        byte[] expectedStart =
        [
            0x03,                   // type 3, destination unreachable
            0x03,                   // code 3, port unreachable
            0x7A, 0x1E,             // checksum
            0x00, 0x00, 0x00, 0x00, // unused
        ];
        CollectionAssert.AreEqual(expectedStart, message[..8]);
        CollectionAssert.AreEqual(TunnelTestPackets.UdpPacket()[..28], message[8..]);
    }

    [TestMethod]
    public void WritePortUnreachable_PacketShorterThanTwentyEightBytes_QuotesAllOfIt()
    {
        byte[] shortPacket = [0x01, 0x02, 0x03, 0x04, 0x05, 0x06, 0x07, 0x08, 0x09, 0x0A];

        var message = IcmpMessages.WritePortUnreachable(shortPacket);

        Assert.AreEqual((byte)0xE3, message[2]);
        Assert.AreEqual((byte)0xDE, message[3]);
        CollectionAssert.AreEqual(shortPacket, message[8..]);
    }
}
