namespace Surl.Tls13;

/// <summary>The encrypted_client_hello extension of a ClientHello, RFC 9849 section 5.</summary>
[TestClass]
public sealed class EchClientHelloExtensionTests
{
    [TestMethod]
    [DataRow("static-8.21.0-win-ech-hard.bin", 7, 176)]
    [DataRow("static-8.21.0-win-ech-grease.bin", 178, 144)]
    public void Read_RecordedUpstreamCurlOffer_ReadsSuiteConfigIdEncAndPayload(string fixture, int configId, int payloadLength)
    {
        var record = UnitTestFixtures.Read(fixture);
        var hello = ClientHello.Read(record.AsSpan(5));
        var data = hello.Extensions.Single(extension => extension.Type == TlsExtensionType.EncryptedClientHello).Data;

        var offer = EchClientHelloExtension.Read(data.Span).Outer!;

        Assert.AreEqual(new EchCipherSuite(1, 1), offer.CipherSuite);
        Assert.AreEqual((byte)configId, offer.ConfigId);
        Assert.HasCount(32, offer.EncapsulatedKey.ToArray());
        CollectionAssert.AreEqual(data.Span[8..40].ToArray(), offer.EncapsulatedKey.ToArray());
        Assert.HasCount(payloadLength, offer.Payload.ToArray());
        CollectionAssert.AreEqual(data.Span[^payloadLength..].ToArray(), offer.Payload.ToArray());
    }

    [TestMethod]
    public void Read_InnerType_HasNoOuterOffer()
    {
        var extension = EchClientHelloExtension.Read([1]);

        Assert.IsNull(extension.Outer);
    }

    [TestMethod]
    public void Read_EmptyEncapsulatedKey_IsAccepted()
    {
        var offer = EchClientHelloExtension.Read(Convert.FromHexString("00" + "00010003" + "09" + "0000" + "0001AA")).Outer!;

        Assert.AreEqual(new EchCipherSuite(1, 3), offer.CipherSuite);
        Assert.IsTrue(offer.EncapsulatedKey.IsEmpty);
    }

    [TestMethod]
    [DataRow("", DisplayName = "no type")]
    [DataRow("0100", DisplayName = "bytes after an inner type")]
    [DataRow("0000010001", DisplayName = "no config_id")]
    [DataRow("000001000107000200", DisplayName = "enc overruns")]
    [DataRow("000001000107" + "0000" + "0000", DisplayName = "empty payload")]
    [DataRow("000001000107" + "0000" + "0002AA", DisplayName = "payload overruns")]
    [DataRow("000001000107" + "0000" + "0001AA" + "00", DisplayName = "bytes after the payload")]
    public void Read_BadLength_IsDecodeError(string hex)
    {
        var alert = Assert.ThrowsExactly<TlsAlertException>(() => EchClientHelloExtension.Read(Convert.FromHexString(hex)));

        Assert.AreEqual(TlsAlert.DecodeError, alert.Alert);
    }

    [TestMethod]
    public void Read_UnknownType_IsIllegalParameter()
    {
        var alert = Assert.ThrowsExactly<TlsAlertException>(() => EchClientHelloExtension.Read([2]));

        Assert.AreEqual(TlsAlert.IllegalParameter, alert.Alert);
    }
}
