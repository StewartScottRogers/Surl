namespace Surl.Extended.Protocol.DnsQuery;

/// <summary>RFC 9230 section 6.1's <c>ObliviousDoHMessage</c> layout, written by hand.</summary>
[TestClass]
public sealed class ObliviousDohMessageTests
{
    [TestMethod]
    public void Write_AMessage_IsTypeThenEachFieldWithItsLength()
    {
        ObliviousDohMessage message = new(0x01, [0xAA, 0xBB], [1, 2, 3]);

        Assert.AreEqual("01" + "0002aabb" + "0003010203", Convert.ToHexStringLower(message.Write()));
    }

    [TestMethod]
    public void TryRead_TheWrittenMessage_ReadsItBack()
    {
        bool read = ObliviousDohMessage.TryRead(Convert.FromHexString("020000" + "0001ff"), out ObliviousDohMessage message);

        Assert.IsTrue(read);
        Assert.AreEqual(ObliviousDohMessage.ResponseType, message.MessageType);
        Assert.IsEmpty(message.KeyId);
        CollectionAssert.AreEqual(new byte[] { 0xFF }, message.EncryptedMessage);
    }

    [TestMethod]
    [DataRow("")]
    [DataRow("01")]
    [DataRow("0100")]
    [DataRow("01" + "0002aa")]
    [DataRow("01" + "0000")]
    [DataRow("01" + "0000" + "0003aabb")]
    [DataRow("01" + "0000" + "0000")]
    [DataRow("01" + "0000" + "0001aa" + "00")]
    public void TryRead_BytesThatAreNoMessage_IsFalse(string hex)
    {
        Assert.IsFalse(ObliviousDohMessage.TryRead(Convert.FromHexString(hex), out _));
    }

    [TestMethod]
    public void Write_AnEmptyEncryptedMessage_Throws()
    {
        ObliviousDohMessage message = new(0x01, [], []);

        Assert.ThrowsExactly<InvalidOperationException>(() => message.Write());
    }

    [TestMethod]
    public void Write_AKeyIdOver65535Bytes_Throws()
    {
        ObliviousDohMessage message = new(0x01, new byte[65536], [1]);

        Assert.ThrowsExactly<InvalidOperationException>(() => message.Write());
    }

    [TestMethod]
    public void Write_AnEncryptedMessageOver65535Bytes_Throws()
    {
        ObliviousDohMessage message = new(0x01, [], new byte[65536]);

        Assert.ThrowsExactly<InvalidOperationException>(() => message.Write());
    }
}
