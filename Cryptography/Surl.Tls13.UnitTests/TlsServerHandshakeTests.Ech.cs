using System.Security.Cryptography;
using System.Text;
using Surl.Cryptography.Hpke;

namespace Surl.Tls13;

/// <summary>
/// Encrypted Client Hello (RFC 9849) as ADR-0240 has the server serve it, with the fixtures' throwaway
/// test key, against offers the test client seals itself and ClientHellos recorded from curl 8.21.0.
/// </summary>
public sealed partial class TlsServerHandshakeTests
{
    private const ushort EchExtension = 0xFE0D;
    private const byte FixtureConfigId = 7;
    private const int RecordHeaderLength = 5;

    private static readonly byte[] EchSessionId = [.. Enumerable.Range(100, 32).Select(value => (byte)value)];

    [TestMethod]
    [DataRow((ushort)1)]
    [DataRow((ushort)3)]
    public void Receive_AcceptedEchOffer_CompletesOnTheInnerClientHelloWithoutRetryConfigs(ushort aeadId)
    {
        using var handshake = EchHandshake();
        var client = UnitTestTlsClient.WithX25519Share();
        var offer = new EchOffer(client.PublicShare) { AeadId = aeadId };

        var output = handshake.Receive(TlsEncryptionLevel.Initial, offer.Outer);
        var verified = client.VerifyServerFlight([offer.Inner], output.Initial, output.Handshake);
        handshake.Receive(TlsEncryptionLevel.Handshake, verified.ClientFinished);

        Assert.IsTrue(handshake.IsComplete);
        Assert.AreEqual("inner.test", handshake.ClientHello!.ServerName);
        CollectionAssert.AreEqual(EchSessionId, handshake.ClientHello.LegacySessionId);
        Assert.IsNull(FindRetryConfigs(verified.EncryptedExtensions));
        CollectionAssert.AreEqual(verified.ApplicationSecrets.Server, output.ApplicationSecrets!.Server);
    }

    [TestMethod]
    [DataRow(HpkeKem.DhKemP256HkdfSha256, HpkeKdf.HkdfSha256, HpkeAead.Aes128Gcm)]
    [DataRow(HpkeKem.DhKemP384HkdfSha384, HpkeKdf.HkdfSha384, HpkeAead.Aes256Gcm)]
    [DataRow(HpkeKem.DhKemP521HkdfSha512, HpkeKdf.HkdfSha512, HpkeAead.Aes256Gcm)]
    [DataRow(HpkeKem.DhKemX448HkdfSha512, HpkeKdf.HkdfSha512, HpkeAead.ChaCha20Poly1305)]
    public void Receive_EchOfferToAKeyOfAnotherSuite_CompletesOnTheInnerClientHello(HpkeKem kem, HpkeKdf kdf, HpkeAead aead)
    {
        var privateKey = new byte[HpkeKeyPair.PrivateKeySize(kem)];
        privateKey[^1] = 2;
        var contents = new EchConfigContents(
            FixtureConfigId,
            (ushort)kem,
            new HpkeKeyPair(kem, privateKey).PublicKey,
            [new EchCipherSuite((ushort)kdf, (ushort)aead)],
            64,
            "public.test",
            []);
        var key = new EchServerKey(EchConfig.Create(contents), privateKey);
        using var handshake = EchHandshake(key);
        var client = UnitTestTlsClient.WithX25519Share();
        var offer = new EchOffer(client.PublicShare) { Config = key.Config, KdfId = (ushort)kdf, AeadId = (ushort)aead };

        var output = handshake.Receive(TlsEncryptionLevel.Initial, offer.Outer);
        var verified = client.VerifyServerFlight([offer.Inner], output.Initial, output.Handshake);
        handshake.Receive(TlsEncryptionLevel.Handshake, verified.ClientFinished);

        Assert.IsTrue(handshake.IsComplete);
        Assert.AreEqual("inner.test", handshake.ClientHello!.ServerName);
    }

    [TestMethod]
    public void Receive_AcceptedEchOffer_PutsTheSpecificationsAcceptConfirmationAtTheEndOfTheServerRandom()
    {
        using var handshake = EchHandshake();
        var offer = new EchOffer(UnitTestTlsClient.WithX25519Share().PublicShare);

        var output = handshake.Receive(TlsEncryptionLevel.Initial, offer.Outer);

        var expected = UnitTestTlsClient.EchAcceptConfirmation(HashAlgorithmName.SHA256, offer.Inner, output.Initial);
        CollectionAssert.AreEqual(expected, output.Initial[30..38]);
    }

    [TestMethod]
    [DataRow(true, FixtureConfigId, true, "public.test", DisplayName = "opened")]
    [DataRow(true, (byte)8, false, null, DisplayName = "no served key opens it")]
    [DataRow(false, FixtureConfigId, false, null, DisplayName = "no keys served")]
    public void Receive_EchOffer_SaysItWasOfferedAndTheOuterNameOnlyWhenAccepted(bool serveKeys, byte configId, bool accepted, string? outerName)
    {
        using var handshake = EchHandshake(serveKeys: serveKeys);
        var offer = new EchOffer(UnitTestTlsClient.WithX25519Share().PublicShare) { ConfigId = configId };

        handshake.Receive(TlsEncryptionLevel.Initial, offer.Outer);

        Assert.IsTrue(handshake.IsEchOffered);
        Assert.AreEqual(accepted, handshake.IsEchAccepted);
        Assert.AreEqual(outerName, handshake.EchOuterServerName);
    }

    [TestMethod]
    public void Receive_ClientHelloWithoutEch_SaysNoneWasOffered()
    {
        using var handshake = EchHandshake();
        var client = UnitTestTlsClient.WithX25519Share();

        handshake.Receive(TlsEncryptionLevel.Initial, new UnitTestClientHelloBuilder { KeyShares = [(0x001D, client.PublicShare)] }.Write());

        Assert.IsFalse(handshake.IsEchOffered);
        Assert.IsFalse(handshake.IsEchAccepted);
        Assert.IsNull(handshake.EchOuterServerName);
    }

    [TestMethod]
    public void Receive_RecordedCurlEchHardClientHello_OpensItAndTakesTheInnerName()
    {
        using var handshake = EchHandshake();

        var output = handshake.Receive(TlsEncryptionLevel.Initial, RecordedEchClientHello("static-8.21.0-win-ech-hard.bin"));

        Assert.AreEqual("inner.test", handshake.ClientHello!.ServerName);
        Assert.AreNotEqual(0, output.Handshake.Length);
    }

    [TestMethod]
    public void Receive_RecordedCurlGreaseClientHello_ContinuesOnTheOuterHelloWithRetryConfigs()
    {
        using var handshake = EchHandshake();
        var recorded = RecordedEchClientHello("static-8.21.0-win-ech-grease.bin");
        var client = UnitTestTlsClient.WithX25519MlKem768Share();
        var clientHello = client.WithShareReplaced(
            recorded, ClientHello.Read(recorded).KeyShares!.Single(share => share.Group == TlsNamedGroup.X25519MlKem768).KeyExchange.Span);

        var output = handshake.Receive(TlsEncryptionLevel.Initial, clientHello);
        var verified = client.VerifyServerFlight([clientHello], output.Initial, output.Handshake);
        handshake.Receive(TlsEncryptionLevel.Handshake, verified.ClientFinished);

        Assert.IsTrue(handshake.IsComplete);
        Assert.AreEqual("inner.test", handshake.ClientHello!.ServerName);
        CollectionAssert.AreEqual(UnitTestFixtures.Read("ech-config-list.bin"), FindRetryConfigs(verified.EncryptedExtensions));
    }

    [TestMethod]
    [DataRow("unknown config_id")]
    [DataRow("suite the configuration does not list")]
    [DataRow("enc of the wrong length")]
    [DataRow("enc of low order")]
    [DataRow("changed payload")]
    [DataRow("payload shorter than a tag")]
    public void Receive_EchOfferThatDoesNotOpen_ContinuesOnTheOuterHelloWithRetryConfigs(string fault)
    {
        using var handshake = EchHandshake();
        var client = UnitTestTlsClient.WithX25519Share();
        var offer = fault switch
        {
            "unknown config_id" => new EchOffer(client.PublicShare) { ConfigId = 8 },
            "suite the configuration does not list" => new EchOffer(client.PublicShare) { SentAeadId = 2 },
            "enc of the wrong length" => new EchOffer(client.PublicShare) { Enc = new byte[31] },
            "enc of low order" => new EchOffer(client.PublicShare) { Enc = new byte[32] },
            "changed payload" => new EchOffer(client.PublicShare) { ChangePayload = payload => [.. payload[..^1], (byte)(payload[^1] ^ 1)] },
            _ => new EchOffer(client.PublicShare) { ChangePayload = _ => [1] },
        };

        var output = handshake.Receive(TlsEncryptionLevel.Initial, offer.Outer);
        var verified = client.VerifyServerFlight([offer.Outer], output.Initial, output.Handshake);
        handshake.Receive(TlsEncryptionLevel.Handshake, verified.ClientFinished);

        Assert.IsTrue(handshake.IsComplete);
        Assert.AreEqual("public.test", handshake.ClientHello!.ServerName);
        CollectionAssert.AreEqual(UnitTestFixtures.Read("ech-config-list.bin"), FindRetryConfigs(verified.EncryptedExtensions));
    }

    [TestMethod]
    [DataRow((ushort)4, (ushort)1, DisplayName = "a KDF RFC 9180 does not name")]
    [DataRow((ushort)1, (ushort)0xFFFF, DisplayName = "the export-only AEAD")]
    public void Receive_EchOfferOfAListedSuiteTheServerCannotOpen_ContinuesOnTheOuterHello(ushort kdfId, ushort aeadId)
    {
        var fixture = FixtureEchKey();
        var contents = fixture.Config.Contents! with { CipherSuites = [new EchCipherSuite(kdfId, aeadId)] };
        using var handshake = EchHandshake(new EchServerKey(EchConfig.Create(contents), new byte[32]));
        var client = UnitTestTlsClient.WithX25519Share();
        var offer = new EchOffer(client.PublicShare) { SentKdfId = kdfId, SentAeadId = aeadId };

        var output = handshake.Receive(TlsEncryptionLevel.Initial, offer.Outer);
        var verified = client.VerifyServerFlight([offer.Outer], output.Initial, output.Handshake);

        Assert.AreEqual("public.test", handshake.ClientHello!.ServerName);
        Assert.IsNotNull(FindRetryConfigs(verified.EncryptedExtensions));
    }

    [TestMethod]
    public void Receive_ClientHelloWithoutEchWhenKeysAreServed_SendsNoRetryConfigs()
    {
        using var handshake = EchHandshake();
        var client = UnitTestTlsClient.WithX25519Share();
        var clientHello = new UnitTestClientHelloBuilder { KeyShares = [(0x001D, client.PublicShare)] }.Write();

        var output = handshake.Receive(TlsEncryptionLevel.Initial, clientHello);
        var verified = client.VerifyServerFlight([clientHello], output.Initial, output.Handshake);

        Assert.IsNull(FindRetryConfigs(verified.EncryptedExtensions));
    }

    [TestMethod]
    public void Receive_EchOfferWhenNoKeysAreServed_IgnoresTheExtension()
    {
        using var handshake = EchHandshake(serveKeys: false);
        var client = UnitTestTlsClient.WithX25519Share();
        var offer = new EchOffer(client.PublicShare);

        var output = handshake.Receive(TlsEncryptionLevel.Initial, offer.Outer);
        var verified = client.VerifyServerFlight([offer.Outer], output.Initial, output.Handshake);

        Assert.AreEqual("public.test", handshake.ClientHello!.ServerName);
        Assert.IsNull(FindRetryConfigs(verified.EncryptedExtensions));
    }

    [TestMethod]
    [DataRow(new byte[] { 1 }, DisplayName = "type inner on the wire")]
    [DataRow(new byte[] { 2 }, DisplayName = "unknown type")]
    public void Receive_EchExtensionThatIsNotTheOuterVariant_FailsWithIllegalParameter(byte[] data)
    {
        using var handshake = EchHandshake();
        var clientHello = new UnitTestClientHelloBytes { Extensions = [(43, [2, 3, 4]), (EchExtension, data)] }.Write();

        AssertAlert(TlsAlert.IllegalParameter, () => handshake.Receive(TlsEncryptionLevel.Initial, clientHello));
    }

    [TestMethod]
    public void Receive_OpenedInnerHelloWithoutTheInnerExtension_FailsWithIllegalParameter()
    {
        using var handshake = EchHandshake();
        var offer = new EchOffer(UnitTestTlsClient.WithX25519Share().PublicShare) { OmitInnerExtension = true };

        AssertAlert(TlsAlert.IllegalParameter, () => handshake.Receive(TlsEncryptionLevel.Initial, offer.Outer));
    }

    [TestMethod]
    [DataRow((ushort)0xFE0C, (ushort)0x0020, 32, DisplayName = "another version")]
    [DataRow((ushort)0xFE0D, (ushort)0x0013, 32, DisplayName = "a KEM RFC 9180 does not name")]
    [DataRow((ushort)0xFE0D, (ushort)0x0010, 31, DisplayName = "a short P-256 private key")]
    [DataRow((ushort)0xFE0D, (ushort)0x0020, 31, DisplayName = "a short private key")]
    public void EchServerKey_ConfigurationOrKeyItCannotOpenWith_IsRefused(ushort version, ushort kemId, int keyLength)
    {
        var contents = FixtureEchKey().Config.Contents! with { KemId = kemId };
        var encoded = EchConfig.Create(contents).Encoded.ToArray();
        encoded[1] = (byte)version;
        var config = EchConfigList.Read([0, (byte)encoded.Length, .. encoded])[0];

        Assert.ThrowsExactly<ArgumentException>(() => new EchServerKey(config, new byte[keyLength]));
    }

    /// <summary>The fixtures' throwaway test key and its configuration (RFC 9934): the PKCS #8 block ends with the X25519 key.</summary>
    private static EchServerKey FixtureEchKey()
    {
        var pem = Encoding.ASCII.GetString(UnitTestFixtures.Read("throwaway-test-ech-key.pem"));
        var privateKeyBlock = PemEncoding.Find(pem);
        var privateKey = Convert.FromBase64String(pem[privateKeyBlock.Base64Data]);
        var rest = pem[privateKeyBlock.Location.End..];
        var list = Convert.FromBase64String(rest[PemEncoding.Find(rest).Base64Data]);
        return new EchServerKey(EchConfigList.Read(list)[0], privateKey[^32..]);
    }

    private static TlsServerHandshake EchHandshake(bool serveKeys = true) =>
        EchHandshake(serveKeys ? [FixtureEchKey()] : Array.Empty<EchServerKey>());

    private static TlsServerHandshake EchHandshake(params EchServerKey[] echKeys)
    {
        var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var options = new TlsServerHandshakeOptions
        {
            CertificateChain = [UnitTestCertificates.SelfSigned(key)],
            CertificateKey = key,
            EchKeys = echKeys,
        };
        return new TlsServerHandshake(options, RandomNumberGenerator.Create());
    }

    private static byte[] RecordedEchClientHello(string fixture) => UnitTestFixtures.Read(fixture)[RecordHeaderLength..];

    /// <summary>The data of EncryptedExtensions' encrypted_client_hello, or null when it has none.</summary>
    private static byte[]? FindRetryConfigs(byte[] encryptedExtensions) =>
        TlsExtensionBlock.Find(TlsExtensionBlock.Read(encryptedExtensions.AsSpan(6)), TlsExtensionType.EncryptedClientHello)?.Data.ToArray();

    /// <summary>
    /// A ClientHelloOuter naming public.test that seals a ClientHelloInner naming inner.test to the
    /// fixture configuration, written from RFC 9849 sections 5 and 6.1.
    /// </summary>
    private sealed class EchOffer(byte[]? keyShare)
    {
        private byte[]? outer;
        private HpkeContext? context;

        /// <summary>
        /// The first offer, when this one is in the second ClientHello: it seals with that offer's
        /// HPKE context and sends an empty <c>enc</c> (RFC 9849 section 6.1.5).
        /// </summary>
        public EchOffer? RetryOf { get; init; }

        /// <summary>Whether the outer hello carries no <c>encrypted_client_hello</c> at all.</summary>
        public bool OmitOuterExtension { get; init; }

        public byte ConfigId { get; init; } = FixtureConfigId;

        /// <summary>The configuration sealed to; the fixture key's unless set.</summary>
        public EchConfig? Config { get; init; }

        /// <summary>The KDF the payload is sealed with.</summary>
        public ushort KdfId { get; init; } = 1;

        /// <summary>The AEAD the payload is sealed with.</summary>
        public ushort AeadId { get; init; } = 1;

        /// <summary>The KDF the extension names, when it is not the one sealed with.</summary>
        public ushort? SentKdfId { get; init; }

        /// <summary>The AEAD the extension names, when it is not the one sealed with.</summary>
        public ushort? SentAeadId { get; init; }

        public byte[]? Enc { get; init; }

        public Func<byte[], byte[]>? ChangePayload { get; init; }

        public bool OmitInnerExtension { get; init; }

        public byte[] Outer => outer ??= Seal();

        /// <summary>The ClientHelloInner handshake message the server must rebuild: the outer session ID and no padding.</summary>
        public byte[] Inner => Message([32, .. EchSessionId], InnerExtensions());

        /// <summary>The HPKE context once <see cref="Outer"/> has been sealed with it.</summary>
        private HpkeContext SealedContext => Outer.Length > 0 ? context! : throw new InvalidOperationException();

        private byte[] Seal()
        {
            byte[] encoded = [.. Message([0], InnerExtensions())[4..], .. new byte[9]];
            var config = Config ?? FixtureEchKey().Config;
            var kem = (HpkeKem)config.Contents!.KemId;
            var ephemeral = RandomNumberGenerator.GetBytes(HpkeKeyPair.PrivateKeySize(kem));
            // A NIST scalar with a clear top bit is below the curve's order; a P-521 one needs its whole top byte clear.
            ephemeral[0] = kem == HpkeKem.DhKemP521HkdfSha512 ? (byte)0 : (byte)(ephemeral[0] & 0x7F);
            byte[] enc = [];
            context = RetryOf?.SealedContext ?? HpkeBaseMode.SetupBaseS(
                new HpkeSuite(kem, (HpkeKdf)KdfId, (HpkeAead)AeadId),
                config.Contents.PublicKey.Span,
                [.. "tls ech\0"u8, .. config.Encoded.Span],
                ephemeral,
                out enc);
            enc = Enc ?? enc;
            var aad = OuterMessage(enc, new byte[encoded.Length + 16])[4..];
            var payload = context.Seal(aad, encoded);
            return OuterMessage(enc, ChangePayload?.Invoke(payload) ?? payload);
        }

        private byte[] OuterMessage(byte[] enc, byte[] payload)
        {
            var sentKdf = SentKdfId ?? KdfId;
            var sentAead = SentAeadId ?? AeadId;
            byte[] ech =
            [
                0, 0, (byte)sentKdf, (byte)(sentAead >> 8), (byte)sentAead, ConfigId,
                (byte)(enc.Length >> 8), (byte)enc.Length, .. enc,
                (byte)(payload.Length >> 8), (byte)payload.Length, .. payload,
            ];

            // An extension after encrypted_client_hello, so the server must place the payload, not take the message's end.
            (ushort, byte[])[] echExtension = OmitOuterExtension ? [] : [(EchExtension, ech)];
            return Message([32, .. EchSessionId], [.. Extensions("public.test"), .. echExtension, (0xFAFA, [1])]);
        }

        private (ushort, byte[])[] InnerExtensions() =>
            OmitInnerExtension ? Extensions("inner.test") : [.. Extensions("inner.test"), (EchExtension, [1])];

        private (ushort, byte[])[] Extensions(string serverName)
        {
            var name = Encoding.ASCII.GetBytes(serverName);
            byte[] shares = keyShare is null ? [] : [0, 0x1D, 0, (byte)keyShare.Length, .. keyShare];
            return
            [
                (0x0000, [0, (byte)(name.Length + 3), 0, 0, (byte)name.Length, .. name]),
                (0x002B, [2, 3, 4]),
                (0x000A, [0, 2, 0, 0x1D]),
                (0x000D, [0, 2, 4, 3]),
                (0x0033, [0, (byte)shares.Length, .. shares]),
            ];
        }

        private static byte[] Message(byte[] sessionIdVector, (ushort, byte[])[] extensions) =>
            new UnitTestClientHelloBytes { SessionIdVector = sessionIdVector, Extensions = extensions }.Write();
    }
}
