using System.Numerics;
using Surl.Cryptography.BlindRsa;

namespace Surl.PrivacyPass.UnitTests;

[TestClass]
public sealed class TokenKeyTests
{
    [TestMethod]
    public void FromPublicKey_AKeyThatIsNot2048BitsWithExponent65537_Throws()
    {
        var modulus1024 = (BigInteger.One << 1023) + 1;
        var modulus2048 = (BigInteger.One << 2047) + 1;

        Assert.ThrowsExactly<ArgumentNullException>(() => TokenKey.FromPublicKey(null!));
        Assert.ThrowsExactly<ArgumentException>(() => TokenKey.FromPublicKey(new BlindRsaPublicKey(modulus1024, 65537)));
        Assert.ThrowsExactly<ArgumentException>(() => TokenKey.FromPublicKey(new BlindRsaPublicKey(modulus2048, 3)));
    }

    [TestMethod]
    public void TryDecode_TheEncodingItWrote_RoundTrips()
    {
        var key = TestKeys.RfcTokenKey;

        Assert.IsTrue(TokenKey.TryDecode(key.Encode(), out var decoded));
        Assert.AreEqual(key.PublicKey.Modulus, decoded!.PublicKey.Modulus);
        Assert.AreEqual(342, key.Encode().Length);
    }

    [TestMethod]
    public void TryDecode_AnythingElse_IsRefused()
    {
        var good = TestKeys.RfcTokenKey.Encode();
        var wrongPrefix = (byte[])good.Clone();
        wrongPrefix[10] ^= 1;
        var wrongSuffix = (byte[])good.Clone();
        wrongSuffix[^1] ^= 2;
        var smallModulus = (byte[])good.Clone();
        smallModulus[81] = 0x7f;
        var evenModulus = (byte[])good.Clone();
        evenModulus[81 + 255] &= 0xfe;

        foreach (var bytes in new byte[][] { [], good[..341], wrongPrefix, wrongSuffix, smallModulus, evenModulus })
        {
            Assert.IsFalse(TokenKey.TryDecode(bytes, out var key));
            Assert.IsNull(key);
        }
    }
}
