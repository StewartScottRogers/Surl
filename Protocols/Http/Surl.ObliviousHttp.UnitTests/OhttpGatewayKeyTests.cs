using System.Security.Cryptography;
using Surl.Cryptography.Hpke;

namespace Surl.ObliviousHttp.UnitTests;

[TestClass]
public sealed class OhttpGatewayKeyTests
{
    private static readonly byte[] GetRequest = Rfc9458AppendixA.BinaryHttpRequest;

    private static OhttpGatewayKey AppendixAKey() => new(1, Rfc9458AppendixA.GatewayPrivateKey);

    private static byte[] Encapsulate(byte keyId, ushort kem, ushort kdf, ushort aead, byte[] request) =>
        OhttpTestClient.Encapsulate(
            OhttpTestClient.Header(keyId, kem, kdf, aead),
            AppendixAKey().PublicKey,
            Rfc9458AppendixA.EphemeralPrivateKey,
            request,
            out _,
            out _);

    [TestMethod]
    public void Configuration_AppendixAKey_WritesTheAppendixKeyConfigurationBytes()
    {
        var key = AppendixAKey();

        var written = OhttpKeyConfigurationCodec.Write(key.Configuration);

        CollectionAssert.AreEqual(Rfc9458AppendixA.KeyConfiguration, written);
        Assert.AreEqual(1, key.KeyId);
    }

    [TestMethod]
    public void WriteKeyCollection_AppendixAKey_PrefixesTheConfigurationWithItsTwoByteLength()
    {
        var key = AppendixAKey();

        var collection = key.WriteKeyCollection();

        byte[] expected = [0x00, 0x2d, .. Rfc9458AppendixA.KeyConfiguration];
        CollectionAssert.AreEqual(expected, collection);
        Assert.IsTrue(OhttpKeyConfigurationCodec.TryReadCollection(collection, out var read));
        Assert.HasCount(1, read);
        CollectionAssert.AreEqual(Rfc9458AppendixA.KeyConfiguration, OhttpKeyConfigurationCodec.Write(read[0]));
    }

    [TestMethod]
    public void OpenRequest_AppendixAEncapsulatedRequest_OpensToItsBinaryHttpRequest()
    {
        var opened = AppendixAKey().OpenRequest(Rfc9458AppendixA.EncapsulatedRequest);

        Assert.AreEqual(OhttpOpenOutcome.Opened, opened.Outcome);
        CollectionAssert.AreEqual(Rfc9458AppendixA.BinaryHttpRequest, opened.BinaryHttpBytes);
        Assert.AreEqual("GET", opened.Request!.Method);
        Assert.AreEqual("https", opened.Request.Scheme);
        Assert.AreEqual("example.com", opened.Request.Authority);
        Assert.AreEqual("/", opened.Request.Path);
        Assert.IsNotNull(opened.ResponseSealer);
    }

    [TestMethod]
    public void Seal_AppendixAResponseWithItsNonce_EqualsTheAppendixEncapsulatedResponse()
    {
        var opened = AppendixAKey().OpenRequest(Rfc9458AppendixA.EncapsulatedRequest);
        var random = new FixedOhttpRandom(IOhttpRandom.ResponseNonceLabel, Rfc9458AppendixA.ResponseNonce);

        var sealedResponse = opened.ResponseSealer!.Seal(Rfc9458AppendixA.BinaryHttpResponse, random);

        CollectionAssert.AreEqual(Rfc9458AppendixA.EncapsulatedResponse, sealedResponse);
    }

    [TestMethod]
    public void Seal_ResponseRecord_SealsItsBinaryHttpBytes()
    {
        var opened = AppendixAKey().OpenRequest(Rfc9458AppendixA.EncapsulatedRequest);
        var random = new FixedOhttpRandom(IOhttpRandom.ResponseNonceLabel, Rfc9458AppendixA.ResponseNonce);
        var response = new BinaryHttpResponse([], 200, [], ReadOnlyMemory<byte>.Empty, []);
        var expected = opened.ResponseSealer!.Seal(BinaryHttpWriter.WriteResponse(response, BinaryHttpLengthKind.Known), random);

        var sealedResponse = opened.ResponseSealer.Seal(response, BinaryHttpLengthKind.Known, random);

        CollectionAssert.AreEqual(expected, sealedResponse);
    }

    [TestMethod]
    public void Seal_NullRandom_Throws()
    {
        var opened = AppendixAKey().OpenRequest(Rfc9458AppendixA.EncapsulatedRequest);

        Assert.ThrowsExactly<ArgumentNullException>(() => opened.ResponseSealer!.Seal(Rfc9458AppendixA.BinaryHttpResponse, null!));
    }

    [TestMethod]
    public void Seal_ChaCha20Poly1305Request_ResponseOpensWithTheClientsContext()
    {
        var key = AppendixAKey();
        var encapsulated = OhttpTestClient.Encapsulate(
            OhttpTestClient.Header(1, 0x0020, 0x0001, 0x0003),
            key.PublicKey,
            Rfc9458AppendixA.EphemeralPrivateKey,
            GetRequest,
            out var senderContext,
            out var enc);
        var opened = key.OpenRequest(encapsulated);
        var nonce = new byte[32];
        nonce.AsSpan().Fill(7);

        var sealedResponse = opened.ResponseSealer!.Seal(Rfc9458AppendixA.BinaryHttpResponse, new FixedOhttpRandom(IOhttpRandom.ResponseNonceLabel, nonce));

        Assert.AreEqual(OhttpOpenOutcome.Opened, opened.Outcome);
        CollectionAssert.AreEqual(nonce, sealedResponse[..32]);
        var secret = senderContext.Export("message/bhttp response"u8, 32);
        var prk = HKDF.Extract(HashAlgorithmName.SHA256, secret, [.. enc, .. nonce]);
        var aeadKey = HKDF.Expand(HashAlgorithmName.SHA256, prk, 32, "key"u8.ToArray());
        var aeadNonce = HKDF.Expand(HashAlgorithmName.SHA256, prk, 12, "nonce"u8.ToArray());
        var result = HpkeAeadCipher.Open(HpkeAead.ChaCha20Poly1305, aeadKey, aeadNonce, [], sealedResponse.AsSpan(32), out var plaintext);
        Assert.AreEqual(HpkeOpenResult.Opened, result);
        CollectionAssert.AreEqual(Rfc9458AppendixA.BinaryHttpResponse, plaintext);
    }

    [TestMethod]
    public void OpenRequest_UnknownKeyId_IsNamed()
    {
        var opened = AppendixAKey().OpenRequest(Encapsulate(2, 0x0020, 0x0001, 0x0001, GetRequest));

        Assert.AreEqual(OhttpOpenOutcome.UnknownKeyId, opened.Outcome);
        Assert.IsNull(opened.Request);
        Assert.IsNull(opened.ResponseSealer);
        Assert.IsEmpty(opened.BinaryHttpBytes);
    }

    [TestMethod]
    [DataRow((ushort)0x0010, (ushort)0x0001, (ushort)0x0001)]
    [DataRow((ushort)0x0020, (ushort)0x0002, (ushort)0x0001)]
    [DataRow((ushort)0x0020, (ushort)0x0001, (ushort)0x0002)]
    public void OpenRequest_UnsupportedKemKdfOrAead_IsNamed(ushort kem, ushort kdf, ushort aead)
    {
        var message = OhttpTestClient.Encapsulate(
            OhttpTestClient.Header(1, 0x0020, 0x0001, 0x0001), AppendixAKey().PublicKey, Rfc9458AppendixA.EphemeralPrivateKey, GetRequest, out _, out _);
        var header = OhttpTestClient.Header(1, kem, kdf, aead);
        header.CopyTo(message, 0);

        var opened = AppendixAKey().OpenRequest(message);

        Assert.AreEqual(OhttpOpenOutcome.UnsupportedSuite, opened.Outcome);
    }

    [TestMethod]
    [DataRow(0)]
    [DataRow(6)]
    [DataRow(38)]
    public void OpenRequest_ShorterThanTheHeaderAndEncapsulatedKey_IsTruncated(int length)
    {
        var message = Rfc9458AppendixA.EncapsulatedRequest[..length];

        var opened = AppendixAKey().OpenRequest(message);

        Assert.AreEqual(OhttpOpenOutcome.TruncatedMessage, opened.Outcome);
    }

    [TestMethod]
    public void OpenRequest_TamperedCiphertext_IsOpenFailed()
    {
        var message = (byte[])Rfc9458AppendixA.EncapsulatedRequest.Clone();
        message[^1] ^= 1;

        var opened = AppendixAKey().OpenRequest(message);

        Assert.AreEqual(OhttpOpenOutcome.OpenFailed, opened.Outcome);
    }

    [TestMethod]
    public void OpenRequest_CiphertextShorterThanATag_IsOpenFailed()
    {
        var message = Rfc9458AppendixA.EncapsulatedRequest[..(7 + 32 + 5)];

        var opened = AppendixAKey().OpenRequest(message);

        Assert.AreEqual(OhttpOpenOutcome.OpenFailed, opened.Outcome);
    }

    [TestMethod]
    public void OpenRequest_WrongGatewayKey_IsOpenFailed()
    {
        var other = new OhttpGatewayKey(1, new byte[32].Select(_ => (byte)9).ToArray());

        var opened = other.OpenRequest(Rfc9458AppendixA.EncapsulatedRequest);

        Assert.AreEqual(OhttpOpenOutcome.OpenFailed, opened.Outcome);
    }

    [TestMethod]
    public void OpenRequest_LowOrderEncapsulatedKey_IsOpenFailed()
    {
        var message = (byte[])Rfc9458AppendixA.EncapsulatedRequest.Clone();
        Array.Clear(message, 7, 32);

        var opened = AppendixAKey().OpenRequest(message);

        Assert.AreEqual(OhttpOpenOutcome.OpenFailed, opened.Outcome);
    }

    [TestMethod]
    public void OpenRequest_PlaintextIsNotBinaryHttp_IsMalformedBinaryHttp()
    {
        var opened = AppendixAKey().OpenRequest(Encapsulate(1, 0x0020, 0x0001, 0x0001, [0x05]));

        Assert.AreEqual(OhttpOpenOutcome.MalformedBinaryHttp, opened.Outcome);
        Assert.IsNotNull(opened.ResponseSealer);
        Assert.IsNull(opened.Request);
        Assert.IsEmpty(opened.BinaryHttpBytes);
    }

    [TestMethod]
    public void OpenRequest_MoreBytesThanTheLimit_IsTooLarge()
    {
        var opened = AppendixAKey().OpenRequest(Rfc9458AppendixA.EncapsulatedRequest, Rfc9458AppendixA.EncapsulatedRequest.Length - 1);

        Assert.AreEqual(OhttpOpenOutcome.TooLarge, opened.Outcome);
        Assert.IsNull(opened.ResponseSealer);
    }

    [TestMethod]
    public void OpenRequest_AtTheByteLimit_Opens()
    {
        var opened = AppendixAKey().OpenRequest(Rfc9458AppendixA.EncapsulatedRequest, Rfc9458AppendixA.EncapsulatedRequest.Length);

        Assert.AreEqual(OhttpOpenOutcome.Opened, opened.Outcome);
    }

    [TestMethod]
    public void OpenRequest_BinaryHttpMessageOverItsLimits_IsTooLarge()
    {
        var withField = BinaryHttpWriter.WriteRequest(
            new BinaryHttpRequest("GET", "https", "example.test", "/", [new BinaryHttpField("accept", "*/*")], ReadOnlyMemory<byte>.Empty, []),
            BinaryHttpLengthKind.Known);

        var opened = AppendixAKey().OpenRequest(
            Encapsulate(1, 0x0020, 0x0001, 0x0001, withField), binaryHttpLimits: new BinaryHttpLimits { MaxFieldLines = 0 });

        Assert.AreEqual(OhttpOpenOutcome.TooLarge, opened.Outcome);
        Assert.IsNotNull(opened.ResponseSealer);
    }

    [TestMethod]
    public void Create_SameSeed_GivesTheSameKeyEachRun()
    {
        var first = OhttpGatewayKey.Create(1, new SeededOhttpRandom(42));
        var second = OhttpGatewayKey.Create(1, new SeededOhttpRandom(42));
        var other = OhttpGatewayKey.Create(1, new SeededOhttpRandom(43));

        CollectionAssert.AreEqual(first.PublicKey, second.PublicKey);
        CollectionAssert.AreNotEqual(first.PublicKey, other.PublicKey);
    }

    [TestMethod]
    public void Create_CryptographicRandom_GivesADifferentKeyEachTime()
    {
        var random = new CryptographicOhttpRandom();

        var first = OhttpGatewayKey.Create(1, random);
        var second = OhttpGatewayKey.Create(1, random);

        CollectionAssert.AreNotEqual(first.PublicKey, second.PublicKey);
    }

    [TestMethod]
    public void Create_NullRandom_Throws()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => OhttpGatewayKey.Create(1, null!));
    }

    [TestMethod]
    public void Constructor_PrivateKeyNotThirtyTwoBytes_Throws()
    {
        Assert.ThrowsExactly<ArgumentException>(() => new OhttpGatewayKey(1, new byte[31]));
    }

    [TestMethod]
    public void SealedResponse_SeededNonce_RepeatsForTheSameRequestAndSeed()
    {
        var key = AppendixAKey();
        var first = key.OpenRequest(Rfc9458AppendixA.EncapsulatedRequest).ResponseSealer!.Seal(GetRequest, new SeededOhttpRandom(5));
        var second = key.OpenRequest(Rfc9458AppendixA.EncapsulatedRequest).ResponseSealer!.Seal(GetRequest, new SeededOhttpRandom(5));

        CollectionAssert.AreEqual(first, second);
    }
}
