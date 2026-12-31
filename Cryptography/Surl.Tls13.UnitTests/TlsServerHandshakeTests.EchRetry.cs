using System.Security.Cryptography;

namespace Surl.Tls13;

/// <summary>
/// Encrypted Client Hello through a HelloRetryRequest (RFC 9849 sections 7.1.1 and 7.2.1, ADR-0240
/// decision 7): the first ClientHelloInner sends no key share, the second one does.
/// </summary>
public sealed partial class TlsServerHandshakeTests
{
    [TestMethod]
    [DataRow((ushort)1)]
    [DataRow((ushort)3)]
    public void Receive_AcceptedEchOfferThroughAHelloRetryRequest_CompletesOnTheSecondClientHelloInner(ushort aeadId)
    {
        using var handshake = EchHandshake();
        var first = new EchOffer(keyShare: null) { AeadId = aeadId };
        var client = UnitTestTlsClient.WithX25519Share();
        var second = new EchOffer(client.PublicShare) { AeadId = aeadId, RetryOf = first };

        var retry = handshake.Receive(TlsEncryptionLevel.Initial, first.Outer).Initial;
        var output = handshake.Receive(TlsEncryptionLevel.Initial, second.Outer);
        byte[] messageHash = UnitTestTlsClient.MessageHash(HashAlgorithmName.SHA256, first.Inner);
        var verified = client.VerifyServerFlight([messageHash, retry, second.Inner], output.Initial, output.Handshake);
        handshake.Receive(TlsEncryptionLevel.Handshake, verified.ClientFinished);

        Assert.IsTrue(handshake.IsComplete);
        Assert.AreEqual("inner.test", handshake.ClientHello!.ServerName);
        Assert.IsNull(FindRetryConfigs(verified.EncryptedExtensions));
        CollectionAssert.AreEqual(verified.ApplicationSecrets.Server, output.ApplicationSecrets!.Server);
        var accept = UnitTestTlsClient.EchAcceptConfirmation(
            HashAlgorithmName.SHA256, first.Inner, [messageHash, retry, second.Inner], output.Initial);
        CollectionAssert.AreEqual(accept, output.Initial[30..38]);
    }

    [TestMethod]
    public void Receive_AcceptedEchOfferThatNeedsAHelloRetryRequest_PutsTheSpecificationsConfirmationInIt()
    {
        using var handshake = EchHandshake();
        var first = new EchOffer(keyShare: null);

        var retry = handshake.Receive(TlsEncryptionLevel.Initial, first.Outer).Initial;

        CollectionAssert.AreEqual(HelloRetryRequestRandom, retry[6..38]);
        CollectionAssert.AreEqual(new byte[] { 0xFE, 0x0D, 0, 8 }, retry[^12..^8]);
        var expected = UnitTestTlsClient.EchHelloRetryRequestConfirmation(HashAlgorithmName.SHA256, first.Inner, retry);
        CollectionAssert.AreEqual(expected, retry[^8..]);
    }

    [TestMethod]
    [DataRow("changed config_id", TlsAlert.IllegalParameter)]
    [DataRow("changed suite", TlsAlert.IllegalParameter)]
    [DataRow("non-empty enc", TlsAlert.IllegalParameter)]
    [DataRow("no extension", TlsAlert.MissingExtension)]
    [DataRow("changed payload", TlsAlert.DecryptError)]
    [DataRow("payload shorter than a tag", TlsAlert.DecryptError)]
    [DataRow("a new HPKE context", TlsAlert.DecryptError)]
    [DataRow("inner hello without the inner extension", TlsAlert.IllegalParameter)]
    public void Receive_SecondClientHelloWithAFaultyEchOfferAfterAcceptance_FailsWithTheSpecificationsAlert(string fault, TlsAlert alert)
    {
        using var handshake = EchHandshake();
        var first = new EchOffer(keyShare: null);
        var share = UnitTestTlsClient.WithX25519Share().PublicShare;
        var second = fault switch
        {
            "changed config_id" => new EchOffer(share) { RetryOf = first, ConfigId = 8 },
            "changed suite" => new EchOffer(share) { RetryOf = first, SentAeadId = 3 },
            "non-empty enc" => new EchOffer(share) { RetryOf = first, Enc = new byte[32] },
            "no extension" => new EchOffer(share) { RetryOf = first, OmitOuterExtension = true },
            "changed payload" => new EchOffer(share) { RetryOf = first, ChangePayload = payload => [.. payload[..^1], (byte)(payload[^1] ^ 1)] },
            "payload shorter than a tag" => new EchOffer(share) { RetryOf = first, ChangePayload = _ => [1] },
            "a new HPKE context" => new EchOffer(share) { Enc = [] },
            _ => new EchOffer(share) { RetryOf = first, OmitInnerExtension = true },
        };
        handshake.Receive(TlsEncryptionLevel.Initial, first.Outer);

        AssertAlert(alert, () => handshake.Receive(TlsEncryptionLevel.Initial, second.Outer));
    }

    [TestMethod]
    public void Receive_RejectedEchOfferThatNeedsAHelloRetryRequest_RetriesOnTheOuterHelloWithRetryConfigs()
    {
        using var handshake = EchHandshake();
        var first = new EchOffer(keyShare: null) { ConfigId = 8 };
        var client = UnitTestTlsClient.WithX25519Share();
        var second = new EchOffer(client.PublicShare) { ConfigId = 8 };

        var retry = handshake.Receive(TlsEncryptionLevel.Initial, first.Outer).Initial;
        var output = handshake.Receive(TlsEncryptionLevel.Initial, second.Outer);
        var verified = client.VerifyServerFlight(
            [UnitTestTlsClient.MessageHash(HashAlgorithmName.SHA256, first.Outer), retry, second.Outer], output.Initial, output.Handshake);

        Assert.AreEqual(-1, retry.AsSpan().IndexOf([(byte)0xFE, (byte)0x0D]));
        Assert.AreEqual("public.test", handshake.ClientHello!.ServerName);
        CollectionAssert.AreEqual(UnitTestFixtures.Read("ech-config-list.bin"), FindRetryConfigs(verified.EncryptedExtensions));
    }
}
