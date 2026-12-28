using System.Numerics;
using System.Security.Cryptography;
using static Surl.Cryptography.Dsa.Rfc6979DsaKeys;

namespace Surl.Cryptography.Dsa;

/// <summary>Signatures from RFC 6979, appendix A.2, and a toy key worked by hand.</summary>
[TestClass]
public sealed class FipsDsaTests
{
    // p = 11, q = 5, g = 3, x = 2, so y = 9. g^3 mod 11 = 5, so k = 3 makes r zero; with z = 4, k = 1 makes s zero.
    private static readonly DsaPrivateKey Toy = new(11, 5, 3, 2);

    private static readonly DsaPublicKey ToyPublic = new(11, 5, 3, 9);

    // Appendix A.2.1 (1024-bit) and A.2.2 (2048-bit): key size, message, hash, k, r, s.
    [TestMethod]
    [DataRow(1024, "sample", "SHA1", "7BDB6B0FF756E1BB5D53583EF979082F9AD5BD5B", "2E1A0C2562B2912CAAF89186FB0F42001585DA55", "29EFB6B0AFF2D7A68EB70CA313022253B9A88DF5")]
    [DataRow(1024, "sample", "SHA256", "519BA0546D0C39202A7D34D7DFA5E760B318BCFB", "81F2F5850BE5BC123C43F71A3033E9384611C545", "4CDD914B65EB6C66A8AAAD27299BEE6B035F5E89")]
    [DataRow(1024, "test", "SHA1", "5C842DF4F9E344EE09F056838B42C7A17F4A6433", "42AB2052FD43E123F0607F115052A67DCD9C5C77", "183916B0230D45B9931491D4C6B0BD2FB4AAF088")]
    [DataRow(1024, "test", "SHA256", "5A67592E8128E03A417B0484410FB72C0B630E1A", "22518C127299B0F6FDC9872B282B9E70D0790812", "6837EC18F150D55DE95B5E29BE7AF5D01E4FE160")]
    [DataRow(2048, "sample", "SHA1", "888FA6F7738A41BDC9846466ABDB8174C0338250AE50CE955CA16230F9CBD53E", "3A1B2DBD7489D6ED7E608FD036C83AF396E290DBD602408E8677DAABD6E7445A", "D26FCBA19FA3E3058FFC02CA1596CDBB6E0D20CB37B06054F7E36DED0CDBBCCF")]
    [DataRow(2048, "sample", "SHA256", "8926A27C40484216F052F4427CFD5647338B7B3939BC6573AF4333569D597C52", "EACE8BDBBE353C432A795D9EC556C6D021F7A03F42C36E9BC87E4AC7932CC809", "7081E175455F9247B812B74583E9E94F9EA79BD640DC962533B0680793A38D53")]
    [DataRow(2048, "test", "SHA1", "6EEA486F9D41A037B2C640BC5645694FF8FF4B98D066A25F76BE641CCB24BA4F", "C18270A93CFC6063F57A4DFA86024F700D980E4CF4E2CB65A504397273D98EA0", "414F22E5F31A8B6D33295C7539C1C1BA3A6160D7D68D50AC0D3A5BEAC2884FAA")]
    [DataRow(2048, "test", "SHA256", "1D6CE6DDA1C5D37307839CD03AB0A5CBB18E60D800937D67DFB4479AAC8DEAD7", "8190012A1969F9957D56FCCAAD223186F423398D58EF5B3CEFD5A4146A4476F0", "7452A53F7075D417B4B013B278D1BB8BBD21863F5E7B1CEE679CF2188E1AB19E")]
    public void SignAndVerify_Rfc6979Vector_GiveItsRAndSAndVerifyIt(int bits, string message, string hashName, string k, string r, string s)
    {
        var hash = Hash(message, hashName);
        var (privateKey, publicKey) = bits == 1024 ? (Private1024, Public1024) : (Private2048, Public2048);

        var signature = FipsDsa.Sign(privateKey, hash, () => Hex(k));

        Assert.AreEqual((Hex(r), Hex(s)), signature);
        Assert.IsTrue(FipsDsa.Verify(publicKey, hash, Hex(r), Hex(s)));
    }

    [TestMethod]
    public void Verify_Rfc6979SignatureOfAnotherMessage_IsFalse() =>
        Assert.IsFalse(FipsDsa.Verify(
            Public1024,
            Hash("test", "SHA1"),
            Hex("2E1A0C2562B2912CAAF89186FB0F42001585DA55"),
            Hex("29EFB6B0AFF2D7A68EB70CA313022253B9A88DF5")));

    [TestMethod]
    public void Sign_DrawnK_VerifiesUnderItsKeyAndNotUnderAnother()
    {
        var hash = Hash("sample", "SHA256");

        var (r, s) = FipsDsa.Sign(Private2048, hash);

        Assert.IsTrue(FipsDsa.Verify(Public2048, hash, r, s));
        Assert.IsFalse(FipsDsa.Verify(Public2048 with { Y = Public2048.Y - 1 }, hash, r, s));
    }

    [TestMethod]
    public void Sign_DrawnK_DiffersFromOneSignatureToTheNext()
    {
        var hash = Hash("sample", "SHA1");

        Assert.AreNotEqual(FipsDsa.Sign(Private1024, hash).R, FipsDsa.Sign(Private1024, hash).R);
    }

    [TestMethod]
    public void Sign_FirstKGivesNonZeroRAndS_IsThatPair() =>
        Assert.AreEqual((new BigInteger(3), BigInteger.One), FipsDsa.Sign(Toy, [0x00], Ks(1)));

    [TestMethod]
    public void Sign_KMakesRZero_DrawsAnotherK() =>
        Assert.AreEqual((new BigInteger(3), BigInteger.One), FipsDsa.Sign(Toy, [0x00], Ks(3, 1)));

    [TestMethod]
    public void Sign_KMakesSZero_DrawsAnotherK() =>
        Assert.AreEqual((new BigInteger(4), BigInteger.One), FipsDsa.Sign(Toy, [0x80], Ks(1, 2)));

    [TestMethod]
    public void Verify_ToySignature_IsTrue() => Assert.IsTrue(FipsDsa.Verify(ToyPublic, [0x80], 4, 1));

    [TestMethod]
    [DataRow(0, 1, DisplayName = "r is zero")]
    [DataRow(-1, 1, DisplayName = "r is negative")]
    [DataRow(5, 1, DisplayName = "r is q")]
    [DataRow(4, 0, DisplayName = "s is zero")]
    [DataRow(4, 5, DisplayName = "s is q")]
    [DataRow(4, 6, DisplayName = "s is q more than the right one")]
    public void Verify_RorSOutOfRange_IsFalse(int r, int s) => Assert.IsFalse(FipsDsa.Verify(ToyPublic, [0x80], r, s));

    [TestMethod]
    [DataRow(0, 5, 3, 9, DisplayName = "p is zero")]
    [DataRow(-11, 5, 3, 9, DisplayName = "p is negative")]
    [DataRow(12, 5, 3, 9, DisplayName = "p is even")]
    [DataRow(11, 0, 3, 9, DisplayName = "q is zero")]
    [DataRow(11, 1, 3, 9, DisplayName = "q is one")]
    [DataRow(11, 6, 3, 9, DisplayName = "q is even")]
    [DataRow(11, 13, 3, 9, DisplayName = "q is over p")]
    [DataRow(11, 5, 1, 9, DisplayName = "g is one")]
    [DataRow(11, 5, 11, 9, DisplayName = "g is p")]
    [DataRow(11, 5, -3, 9, DisplayName = "g is negative")]
    [DataRow(11, 5, 3, 0, DisplayName = "y is zero")]
    [DataRow(11, 5, 3, 1, DisplayName = "y is one")]
    [DataRow(11, 5, 3, 11, DisplayName = "y is p")]
    public void Verify_ValuesThatFormNoKey_IsFalse(int p, int q, int g, int y) =>
        Assert.IsFalse(FipsDsa.Verify(new DsaPublicKey(p, q, g, y), [0x80], 1, 1));

    [TestMethod]
    public void Verify_PrimeOrSubgroupTooLongToCheck_IsFalse()
    {
        var hugePrime = (BigInteger.One << FipsDsa.MaxVerifiedPrimeBits) + 1;
        var longSubgroup = (BigInteger.One << FipsDsa.MaxVerifiedSubgroupBits) + 1;

        Assert.IsFalse(FipsDsa.Verify(Public2048 with { P = hugePrime }, [0x80], 1, 1));
        Assert.IsFalse(FipsDsa.Verify(Public2048 with { Q = longSubgroup }, [0x80], 1, 1));
    }

    [TestMethod]
    [OSCondition(ConditionMode.Exclude, OperatingSystems.OSX)]
    [DataRow("SHA1")]
    [DataRow("SHA256")]
    public void Sign_PlatformDsaAsTheIndependentCheck_AcceptsItAndItsSignatureVerifiesByHand(string hashName)
    {
        using var platform = DSA.Create(Parameters2048());
        var hash = Hash("sample", hashName);

        var (r, s) = FipsDsa.Sign(DsaPrivateKey.FromParameters(Parameters2048()), hash);
        var theirs = platform.CreateSignature(hash, DSASignatureFormat.IeeeP1363FixedFieldConcatenation);

        Assert.IsTrue(platform.VerifySignature(hash, (byte[])[.. Field(r), .. Field(s)], DSASignatureFormat.IeeeP1363FixedFieldConcatenation));
        Assert.IsTrue(FipsDsa.Verify(
            DsaPublicKey.FromParameters(Parameters2048()),
            hash,
            new BigInteger(theirs.AsSpan(0, 32), isUnsigned: true, isBigEndian: true),
            new BigInteger(theirs.AsSpan(32), isUnsigned: true, isBigEndian: true)));
    }

    [TestMethod]
    public void FromParameters_HoldsTheFieldsAsUnsignedNumbers()
    {
        var privateKey = DsaPrivateKey.FromParameters(Parameters2048());

        Assert.AreEqual((P2048, Q2048, G2048, X2048), (privateKey.P, privateKey.Q, privateKey.G, privateKey.X));
        Assert.AreEqual(Public2048, DsaPublicKey.FromParameters(Parameters2048()));
    }

    [TestMethod]
    public void FromParameters_MissingField_Throws()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => DsaPrivateKey.FromParameters(default));
        Assert.ThrowsExactly<ArgumentNullException>(() => DsaPublicKey.FromParameters(default));
    }

    [TestMethod]
    public void SignAndVerify_NullKey_Throws()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => FipsDsa.Sign(null!, [0x00]));
        Assert.ThrowsExactly<ArgumentNullException>(() => FipsDsa.Verify(null!, [0x00], 1, 1));
    }

    private static DSAParameters Parameters2048() => new()
    {
        P = Field(P2048, 256),
        Q = Field(Q2048),
        G = Field(G2048, 256),
        Y = Field(Y2048, 256),
        X = Field(X2048),
    };

    private static byte[] Field(BigInteger value, int length = 32)
    {
        var bytes = value.ToByteArray(isUnsigned: true, isBigEndian: true);

        return [.. new byte[length - bytes.Length], .. bytes];
    }

    private static byte[] Hash(string message, string hashName) =>
        CryptographicOperations.HashData(new HashAlgorithmName(hashName), System.Text.Encoding.ASCII.GetBytes(message));

    private static Func<BigInteger> Ks(params BigInteger[] ks)
    {
        var queue = new Queue<BigInteger>(ks);

        return queue.Dequeue;
    }
}
