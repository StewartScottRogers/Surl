using System.Security.Cryptography;
using System.Text;

namespace Surl.PrivacyPass.UnitTests;

[TestClass]
public sealed class TokenChallengeTests
{
    private static readonly byte[] Context = new byte[32];

    [TestMethod]
    public void Encode_ALayoutWrittenByHand_IsTheRfc9577Structure()
    {
        var challenge = new TokenChallenge(2, "ab", Context, "c");

        var expected = new List<byte> { 0x00, 0x02, 0x00, 0x02, (byte)'a', (byte)'b', 0x20 };
        expected.AddRange(Context);
        expected.AddRange([0x00, 0x01, (byte)'c']);
        CollectionAssert.AreEqual(expected, challenge.Encode());
        CollectionAssert.AreEqual(SHA256.HashData(challenge.Encode()), challenge.ComputeDigest());
        Assert.AreEqual((ushort)2, challenge.TokenType);
        Assert.AreEqual("ab", challenge.IssuerName);
        Assert.AreEqual("c", challenge.OriginInfo);
        Assert.AreEqual(32, challenge.RedemptionContext.Length);
    }

    [TestMethod]
    public void Constructor_AFieldOutsideTheRfc_Throws()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => new TokenChallenge(2, null!, [], ""));
        Assert.ThrowsExactly<ArgumentNullException>(() => new TokenChallenge(2, "a", [], null!));
        Assert.ThrowsExactly<ArgumentException>(() => new TokenChallenge(2, "", [], ""));
        Assert.ThrowsExactly<ArgumentException>(() => new TokenChallenge(2, new string('a', 65536), [], ""));
        Assert.ThrowsExactly<ArgumentException>(() => new TokenChallenge(2, "a", new byte[5], ""));
        Assert.ThrowsExactly<ArgumentException>(() => new TokenChallenge(2, "é", [], ""));
        Assert.ThrowsExactly<ArgumentException>(() => new TokenChallenge(2, "a", [], "é"));
        Assert.ThrowsExactly<ArgumentException>(() => new TokenChallenge(2, "a", [], new string('a', 65536)));
    }

    [TestMethod]
    public void TryParse_AWellFormedChallengeWithEmptyContext_RoundTrips()
    {
        var bytes = new TokenChallenge(7, "issuer", [], "").Encode();

        Assert.IsTrue(TokenChallenge.TryParse(bytes, out var parsed));
        Assert.AreEqual((ushort)7, parsed!.TokenType);
        Assert.AreEqual("issuer", parsed.IssuerName);
        Assert.AreEqual(0, parsed.RedemptionContext.Length);
        CollectionAssert.AreEqual(bytes, parsed.Encode());
    }

    [TestMethod]
    public void TryParse_Malformed_IsRefused()
    {
        var good = new TokenChallenge(2, "ab", Context, "c").Encode();
        var trailing = good.Append((byte)0).ToArray();
        var badContext = new TokenChallenge(2, "ab", [], "c").Encode();
        badContext[6] = 5;
        var oddContext = new byte[] { 0, 2, 0, 1, (byte)'a', 5, 1, 2, 3, 4, 5, 0, 0 };
        var emptyIssuer = new byte[] { 0, 2, 0, 0, 0, 0, 0 };
        var nonAsciiIssuer = new byte[] { 0, 2, 0, 1, 0xC3, 0, 0, 0 };
        var nonAsciiOrigin = new byte[] { 0, 2, 0, 1, (byte)'a', 0, 0, 1, 0xC3 };

        foreach (var bytes in new byte[][] { [], [0], good[..1], good[..3], good[..5], good[..6], good[..(good.Length - 1)], trailing, badContext, oddContext, emptyIssuer, nonAsciiIssuer, nonAsciiOrigin })
        {
            Assert.IsFalse(TokenChallenge.TryParse(bytes, out var parsed));
            Assert.IsNull(parsed);
        }

        Assert.AreEqual("ab", Encoding.ASCII.GetString(good, 4, 2));
    }
}
