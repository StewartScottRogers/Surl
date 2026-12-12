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
