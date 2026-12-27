using System.Numerics;
using System.Security.Cryptography;
using Surl.Cryptography.Ed25519;
using static Surl.Protocol.Ssh.SshTestExchange;

namespace Surl.Protocol.Ssh;

/// <summary>
/// Each host-key algorithm's signature with the parts in the shapes that turn up about one time in
/// 256 or in two: a leading zero byte, and the top bit set (BL-3054). RFC 8332 and RFC 8017 keep
/// an RSA signature as long as the modulus; RFC 4253 section 6.6 keeps <c>ssh-dss</c>'s r and s at
/// 20 bytes each; RFC 5656 section 3.1.2 writes ECDSA's r and s as <c>mpint</c>s; RFC 8709 keeps
/// an Ed25519 signature at 64 bytes.
/// </summary>
[TestClass]
public sealed class SshHostKeySignatureRareShapeTests
{
    // A 1024-bit test key, fixed so that every run signs the same bytes. It guards nothing.
    private const string FixedRsaKey =
        "MIICXQIBAAKBgQDUWJubptnoClociU/TamOIEl3FLajAlp+xXtN0DgpRL9j8gD0zrAUZczg/T5rkcGkA1BVW7qt+5BFvmd/z47avwrPS" +
        "EI/BKlcLpqzRsFpE2yHBmCbRKkhBLeeYEtM2OYfLJL0nfxngAQAW8IUxgjcpILYTuHgDUeN4oF8t+2ts7wIDAQABAoGAP77h59Ys8EW7" +
        "S3nFJvh3LLAmyjysvjP5eKu42swkOL8eap6swMhRN5SpPAhPvWgpfYAtb81yWkNpIJGW84ZWntyKFHmTsIdWy/tGfRNQI9cjVtaVAtJz" +
        "m4FemB+5yJvCs9vciiWXNEjOiB82/DcOIB1dsl7jft7cVM2ErALDetECQQD5p0JXgGpQg0++KWxCFDeO6IDwTJTc1uuCxSICRpf0KWBH" +
        "Tlysh+UjQsihmA0/Apc59PK0VZzv8DR/Sbdr6MjFAkEA2b6Nv+BJQLxLiOuXr6FvFH2Q/k6LoZlwQKRuv2g0v7EF75EDlGF/nY2eE2UE" +
        "OekIUW4W1UQ8CV/RQqlxXPOyIwJBANY84oGUgad2CAh4I57RGpxYic2s6lJZXOFrqjOpwNyWZTjL1lt4gvovZVzGzxczcfMacOywS2zc" +
        "BTD2YaEIssECQBbFrQFyLXcNukCZkwWVNo7ICw/tmwDNkUXRbJusBEg/9UT2v48XG0eY9f1FRUnhKzOI9e5b8oNwd+wm2GpGOk0CQQCw" +
        "38Dw+h27GrcPyDs6NRZEJDA9o2qeiU2LfpilZP0bQQddy0LEDHWdpLPnvHt3v5v5RP93phJI44zJ4BUg4Cn/";

    [TestMethod]
    [DataRow("rsa-sha2-512")]
    [DataRow("rsa-sha2-256")]
    [DataRow("ssh-rsa")]
    public void RsaSignature_WithALeadingZeroByteOrItsTopBitSet_IsAsLongAsTheModulus(string algorithm)
    {
        using var rsa = RSA.Create();
        rsa.ImportRSAPrivateKey(Convert.FromBase64String(FixedRsaKey), out _);
        var hostKey = SshHostKey.FromRsa(rsa);
        foreach (var hasShape in new Func<byte, bool>[] { first => first == 0, first => first >= 0x80 })
        {
            var (data, signature) = FirstSignature(
                candidate => Signature(hostKey.Sign(algorithm, candidate), algorithm), candidate => hasShape(candidate[0]));

            Assert.HasCount(128, signature);
            Assert.IsTrue(rsa.VerifyData(data, signature, SshRsaHostKey.HashFor(algorithm), RSASignaturePadding.Pkcs1));
        }
    }

    [TestMethod]
    public void Ed25519Signature_WithAZeroByteAtAnEndOfRorS_StaysSixtyFourBytes()
    {
        var hostKey = SshTestKeys.Ed25519HostKey;
        foreach (var hasShape in new Func<byte[], bool>[]
        {
            raw => raw[0] == 0,
            raw => raw[0] >= 0x80,
            raw => raw[31] == 0,
            raw => raw[32] == 0,
            raw => raw[63] == 0,
        })
        {
            var (data, signature) = FirstSignature(candidate => Signature(hostKey.Sign("ssh-ed25519", candidate), "ssh-ed25519"), hasShape);

            Assert.HasCount(64, signature);
            Assert.IsTrue(Ed25519.Verify(SshTestKeys.Ed25519PublicKey, data, signature));
        }
    }

    // The platform draws ECDSA's nonce, so r and s cannot be fixed by signing: the fixed-width
    // signature the platform returns is written here and encoded as the server encodes it.
    [TestMethod]
    [DataRow(32)]
    [DataRow(48)]
    [DataRow(66)]
    public void EcdsaSignatureValues_InEveryRareShape_AreCanonicalMpints(int fieldLength)
    {
        byte[] leadingZero = [0, 0x7F, .. Enumerable.Repeat((byte)0x11, fieldLength - 2)];
        byte[] zeroThenTopBit = [0, 0x80, .. Enumerable.Repeat((byte)0x22, fieldLength - 2)];
        byte[] topBit = [0x80, .. Enumerable.Repeat((byte)0x33, fieldLength - 1)];

        CollectionAssert.AreEqual(
            Concat(Str(leadingZero[1..]), Str(zeroThenTopBit)),
            SshEcdsaHostKey.EncodeSignatureValues([.. leadingZero, .. zeroThenTopBit]));
        CollectionAssert.AreEqual(
            Concat(Str([0, .. topBit]), Str([1])),
            SshEcdsaHostKey.EncodeSignatureValues([.. topBit, .. new byte[fieldLength - 1], 1]));
    }

    [TestMethod]
    public void DsaSignature_WithShortOrTopBitValues_KeepsTwentyBytesForEach()
    {
        byte[] topBit = [0x80, .. new byte[19]];

        CollectionAssert.AreEqual(
            (byte[])[.. new byte[19], 1, .. topBit],
            SshDsaHostKey.EncodeSignature(1, new BigInteger(topBit, isUnsigned: true, isBigEndian: true)));
        CollectionAssert.AreEqual(
            (byte[])[0, .. Enumerable.Repeat((byte)0xFF, 19), .. new byte[18], 1, 0],
            SshDsaHostKey.EncodeSignature((BigInteger.One << 152) - 1, 256));
    }

    private static byte[] Str(byte[] bytes) => Concat(UInt32((uint)bytes.Length), bytes);

    // The signature inside the blob, after checking the algorithm name before it.
    private static byte[] Signature(byte[] blob, string algorithm)
    {
        var reader = new SshWireReader(blob);
        CollectionAssert.AreEqual(Ascii(algorithm), reader.ReadString().ToArray());
        var signature = reader.ReadString().ToArray();
        Assert.AreEqual(0, reader.Remaining);

        return signature;
    }

    // RSA PKCS #1 v1.5 and Ed25519 signatures are deterministic, so the first data that gives a
    // shape is the same on every run.
    private static (byte[] Data, byte[] Signature) FirstSignature(Func<byte[], byte[]> sign, Func<byte[], bool> wanted)
    {
        for (var counter = 0; counter < 20_000; counter++)
        {
            var data = BitConverter.GetBytes(counter);
            var signature = sign(data);
            if (wanted(signature))
            {
                return (data, signature);
            }
        }

        throw new AssertFailedException("No signature had the shape.");
    }
}
