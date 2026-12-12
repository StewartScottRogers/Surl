using System.Security.Cryptography;
using Surl.Cryptography.Hpke;
using static Surl.Extended.Protocol.DnsQuery.ObliviousDohTestClient;

namespace Surl.Extended.Protocol.DnsQuery;

/// <summary>The target's opening of a query and sealing of its response (RFC 9230 sections 6.1, 6.2 and 8).</summary>
[TestClass]
public sealed class ObliviousDohTargetTests
{
    private static readonly byte[] DnsResponse = [.. QueryBytes[..2], 0x81, 0x80, .. QueryBytes[4..]];

    private static ObliviousDohTarget NewTarget(long seed = 1) =>
        new(TargetPrivateKey, new SeededObliviousDohRandom(seed));

    private static ObliviousDohOpenedQuery OpenSealed(ObliviousDohTarget target, byte[] plaintext, out HpkeContext context)
    {
        byte[] body = SealQuery(target.KeyId, plaintext, out context);
        return target.Open(body);
    }

    [TestMethod]
    public void Open_AQuerySealedByTheClient_OpensToTheDnsMessage()
    {
        ObliviousDohTarget target = NewTarget();

        ObliviousDohOpenedQuery query = OpenSealed(target, Plaintext(QueryBytes, new byte[10]), out _);

        Assert.AreEqual(ObliviousDohOpenResult.Opened, query.Result);
        CollectionAssert.AreEqual(QueryBytes, query.DnsMessage);
    }

    [TestMethod]
    public void SealResponse_TheAnswer_OpensOnTheClientToTheDnsResponse()
    {
        ObliviousDohTarget target = NewTarget();
        byte[] queryPlaintext = Plaintext(QueryBytes, new byte[3]);
        ObliviousDohOpenedQuery query = OpenSealed(target, queryPlaintext, out HpkeContext clientContext);

        byte[] response = target.SealResponse(query, DnsResponse);
        byte[]? opened = OpenResponse(response, clientContext, queryPlaintext);

        Assert.IsNotNull(opened);
        Assert.AreEqual(0, opened.Length % 468);
        Assert.AreEqual(DnsResponse.Length, (opened[0] << 8) | opened[1]);
        CollectionAssert.AreEqual(DnsResponse, opened[2..(2 + DnsResponse.Length)]);
        Assert.IsTrue(opened[(2 + DnsResponse.Length + 2)..].All(value => value == 0));
    }

    [TestMethod]
    public void SealResponse_TheFields_FollowSection62ByteForByte()
    {
        ObliviousDohTarget target = NewTarget(5);
        byte[] queryPlaintext = Plaintext(QueryBytes, []);
        ObliviousDohOpenedQuery query = OpenSealed(target, queryPlaintext, out HpkeContext clientContext);
        byte[] responseNonce = new SeededObliviousDohRandom(5).NextBytes(ObliviousDohRandomKind.ResponseNonce, 16);

        byte[] response = target.SealResponse(query, DnsResponse);

        // The independent derivation: salt = Q_plain || 0x0010 || resp_nonce, key and nonce by HKDF-Expand, AAD = 0x02 || 0x0010 || resp_nonce.
        byte[] secret = clientContext.Export("odoh response"u8, 16);
        byte[] salt = [.. queryPlaintext, 0x00, 0x10, .. responseNonce];
        byte[] pseudorandomKey = Extract(salt, secret);
        byte[] key = Expand(pseudorandomKey, "odoh key"u8.ToArray(), 16);
        byte[] nonce = Expand(pseudorandomKey, "odoh nonce"u8.ToArray(), 12);
        byte[] aad = [0x02, 0x00, 0x10, .. responseNonce];
        byte[] plaintext = [(byte)(DnsResponse.Length >> 8), (byte)DnsResponse.Length, .. DnsResponse];
        int padding = 468 - plaintext.Length - 2;
        plaintext = [.. plaintext, (byte)(padding >> 8), (byte)padding, .. new byte[padding]];
        byte[] ciphertext = new byte[plaintext.Length];
        byte[] tag = new byte[16];
        using AesGcm aes = new(key, 16);
        aes.Encrypt(nonce, plaintext, ciphertext, tag, aad);
        byte[] expected = new ObliviousDohMessage(0x02, responseNonce, [.. ciphertext, .. tag]).Write();

        Assert.AreEqual(468, plaintext.Length);
        Assert.HasCount(16, responseNonce);
        CollectionAssert.AreEqual(expected, response);
    }

    [TestMethod]
    public void SealResponse_FixedKeysQueryAndSeed_IsThePinnedMessage()
    {
        ObliviousDohTarget target = NewTarget(5);
        ObliviousDohOpenedQuery query = OpenSealed(target, Plaintext(QueryBytes, []), out _);

        byte[] response = target.SealResponse(query, DnsResponse);

        // Pinned bytes: RFC 7748 section 6.1 keys, Q_plain = the whole structure of section 6.1 with empty padding, seed 5. The header
        // (type 0x02, key_id = resp_nonce) is checked against the seeded stream; the sealed part is the value the independent
        // derivation of the test above reproduces, frozen so a change to salt, aad or padding shows here.
        Assert.AreEqual(
            "02001086ab318af0a4c3c6d6d42036becdf99401e4409408f8d8f4372027218bea0e10211b32121afcd7712f145451e1b497" +
            "913262e20d29a5009dc5c6976e7cefaff2650c14b3e2935e62b8adeea4231a1c73e5df5f88369e77008f8c4d77f37f37cc2d" +
            "65118547f6dc52b8b08ee0829251d5b42f2258a1a40e61182e058a1c503c880e697658e3c48fc7b77a275a86c20d078a0735" +
            "f94c111387da6985c88e64df696641203795e420f3d4a5aae2bdd1b57ad83590e7664cc6f4b9254936cde5b30754a30b16b1" +
            "4f88f2b445303319bb972c3d825eb8973aaad9baedac726c9d3e96733dba66c9686c64aedc5a996c8ea4799cade2e8efd9da" +
            "7410be04f5937c0a969e31234cfacf54150d35d23e421a64c70dc853f9ffe7e36457d78a2152c91b2a77d19b95388e9d8f9d" +
            "d6994030678c5eadefd6172d0dc07fa97e5d635cd17cf35e136f1ee1576f1721ec1a66e701dd2ec238b0329a219dbfda6272" +
            "f181747d60af615098a0146cb1bfba0485ce1ec883b1d0b81aaf2998ee090f82233818482998216e974a93858f9945abfe6b" +
            "aea34a4fbf6756bcd915ca802c70257706c91b395f4d0aa0fb4594f6f06cdaef8b52e1784da54f590b01841a30e13684c707" +
            "4e96baefd4177f60f8635047847bb24a63fdb8f7f72757dce39040a02ed6b70759066ccd71f2418c89cd63853c9188626d22" +
            "52d27a86c1",
            Convert.ToHexStringLower(response));
    }

    [TestMethod]
    [DataRow(1)]
    [DataRow(100)]
    [DataRow(463)]
    [DataRow(464)]
    [DataRow(465)]
    [DataRow(1000)]
    public void SealResponse_AnyAnswerSize_PadsThePlaintextToAMultipleOf468(int dnsLength)
    {
        ObliviousDohTarget target = NewTarget();
        ObliviousDohOpenedQuery query = OpenSealed(target, Plaintext(QueryBytes, []), out _);

        byte[] response = target.SealResponse(query, new byte[dnsLength]);

        Assert.IsTrue(ObliviousDohMessage.TryRead(response, out ObliviousDohMessage message));
        int plaintextLength = message.EncryptedMessage.Length - 16;
        Assert.AreEqual(0, plaintextLength % 468);
        Assert.AreEqual((dnsLength + 4 + 467) / 468 * 468, plaintextLength);
    }

    [TestMethod]
    public void SealResponse_TheSameQueryAndTheSameSeed_GivesTheSameBytesEveryRun()
    {
        byte[] body = SealQuery(NewTarget().KeyId, Plaintext(QueryBytes, []), out _);

        byte[] first = AnswerWith(NewTarget(9), body);
        byte[] second = AnswerWith(NewTarget(9), body);
        byte[] otherSeed = AnswerWith(NewTarget(10), body);

        CollectionAssert.AreEqual(first, second);
        CollectionAssert.AreNotEqual(first, otherSeed);
    }

    [TestMethod]
    public void SealResponse_ATamperedResponse_DoesNotOpenOnTheClient()
    {
        ObliviousDohTarget target = NewTarget();
        byte[] queryPlaintext = Plaintext(QueryBytes, []);
        ObliviousDohOpenedQuery query = OpenSealed(target, queryPlaintext, out HpkeContext clientContext);
        byte[] response = target.SealResponse(query, DnsResponse);
        response[^1] ^= 1;

        Assert.IsNull(OpenResponse(response, clientContext, queryPlaintext));
    }

    [TestMethod]
    public void Open_AWrongKeyId_IsUnknownKeyId()
    {
        byte[] body = SealQuery(new byte[32], Plaintext(QueryBytes, []), out _);

        Assert.AreEqual(ObliviousDohOpenResult.UnknownKeyId, NewTarget().Open(body).Result);
    }

    [TestMethod]
    public void Open_AResponseTypeMessage_IsWrongMessageType()
    {
        ObliviousDohTarget target = NewTarget();
        byte[] body = SealQuery(target.KeyId, Plaintext(QueryBytes, []), out _, messageType: 0x02);

        Assert.AreEqual(ObliviousDohOpenResult.WrongMessageType, target.Open(body).Result);
    }

    [TestMethod]
    public void Open_AWrongTypeWithAWrongKeyId_IsWrongMessageTypeFirst()
    {
        byte[] body = SealQuery(new byte[32], Plaintext(QueryBytes, []), out _, messageType: 0x07);

        Assert.AreEqual(ObliviousDohOpenResult.WrongMessageType, NewTarget().Open(body).Result);
    }

    [TestMethod]
    public void Open_ATamperedCiphertext_IsOpenFailed()
    {
        ObliviousDohTarget target = NewTarget();
        byte[] body = SealQuery(target.KeyId, Plaintext(QueryBytes, []), out _);
        body[^1] ^= 1;

        Assert.AreEqual(ObliviousDohOpenResult.OpenFailed, target.Open(body).Result);
    }

    [TestMethod]
    public void Open_ATamperedKeyIdInTheAad_IsUnknownKeyIdNotOpenFailed()
    {
        ObliviousDohTarget target = NewTarget();
        byte[] body = SealQuery(target.KeyId, Plaintext(QueryBytes, []), out _);
        body[4] ^= 1;

        Assert.AreEqual(ObliviousDohOpenResult.UnknownKeyId, target.Open(body).Result);
    }

    [TestMethod]
    public void Open_BytesThatAreNoMessage_IsOpenFailed()
    {
        Assert.AreEqual(ObliviousDohOpenResult.OpenFailed, NewTarget().Open([1, 2, 3]).Result);
    }

    [TestMethod]
    public void Open_AnEncryptedMessageShorterThanAnEncAndATag_IsOpenFailed()
    {
        ObliviousDohTarget target = NewTarget();
        byte[] body = new ObliviousDohMessage(0x01, target.KeyId, new byte[47]).Write();

        Assert.AreEqual(ObliviousDohOpenResult.OpenFailed, target.Open(body).Result);
    }

    [TestMethod]
    public void Open_ALowOrderEncapsulatedKey_IsOpenFailed()
    {
        ObliviousDohTarget target = NewTarget();
        byte[] body = new ObliviousDohMessage(0x01, target.KeyId, new byte[64]).Write();

        Assert.AreEqual(ObliviousDohOpenResult.OpenFailed, target.Open(body).Result);
    }

    [TestMethod]
    public void Open_PaddingWithANonZeroByte_IsBadPadding()
    {
        ObliviousDohOpenedQuery query = OpenSealed(NewTarget(), Plaintext(QueryBytes, [0, 0, 1]), out _);

        Assert.AreEqual(ObliviousDohOpenResult.BadPadding, query.Result);
        Assert.IsEmpty(query.DnsMessage);
    }

    [TestMethod]
    [DataRow("")]
    [DataRow("00")]
    [DataRow("0000" + "0000")]
    [DataRow("0005" + "0102")]
    [DataRow("0001" + "aa" + "00")]
    [DataRow("0001" + "aa" + "0002" + "00")]
    [DataRow("0001" + "aa" + "0000" + "00")]
    public void Open_APlaintextWhoseFieldsAreCutShortEmptyOrTrailed_IsMalformedDnsMessage(string plaintextHex)
    {
        ObliviousDohOpenedQuery query = OpenSealed(NewTarget(), Convert.FromHexString(plaintextHex), out _);

        Assert.AreEqual(ObliviousDohOpenResult.MalformedDnsMessage, query.Result);
    }

    [TestMethod]
    public void Open_ADnsMessageThatIsNotADnsMessage_IsMalformedDnsMessage()
    {
        ObliviousDohOpenedQuery query = OpenSealed(NewTarget(), Plaintext([1, 2, 3], []), out _);

        Assert.AreEqual(ObliviousDohOpenResult.MalformedDnsMessage, query.Result);
    }

    [TestMethod]
    public void SealResponse_AQueryThatDidNotOpen_Throws()
    {
        ObliviousDohTarget target = NewTarget();
        ObliviousDohOpenedQuery refused = target.Open([1, 2, 3]);

        Assert.ThrowsExactly<InvalidOperationException>(() => target.SealResponse(refused, DnsResponse));
    }

    [TestMethod]
    [DataRow(0)]
    [DataRow(65536)]
    public void SealResponse_AnAnswerOfAnUnsealableSize_Throws(int length)
    {
        ObliviousDohTarget target = NewTarget();
        ObliviousDohOpenedQuery query = OpenSealed(target, Plaintext(QueryBytes, []), out _);

        Assert.ThrowsExactly<InvalidOperationException>(() => target.SealResponse(query, new byte[length]));
    }

    [TestMethod]
    public void Arguments_Null_Throw()
    {
        ObliviousDohTarget target = NewTarget();

        Assert.ThrowsExactly<ArgumentNullException>(() => new ObliviousDohTarget(null!, new CryptographicObliviousDohRandom()));
        Assert.ThrowsExactly<ArgumentNullException>(() => new ObliviousDohTarget(TargetPrivateKey, null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => target.SealResponse(null!, DnsResponse));
    }

    private static byte[] AnswerWith(ObliviousDohTarget target, byte[] body) =>
        target.SealResponse(target.Open(body), DnsResponse);
}
