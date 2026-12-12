using System.Security.Cryptography;
using System.Text;

namespace Surl.PrivacyPass.UnitTests;

[TestClass]
public sealed class TokenChallengeBuilderTests
{
    private static TokenChallenge Build(string issuer, string path, string host)
    {
        Assert.IsTrue(TokenChallengeBuilder.TryBuild(issuer, path, host, out var challenge));
        return challenge!;
    }

    [TestMethod]
    public void TryBuild_TwoPaths_GiveDifferentContextsAndDigests_TheSamePathTheSame()
    {
        var a1 = Build("Issuer.Example:8443", "/a", "origin.example");
        var a2 = Build("issuer.example:8443", "/a", "origin.example");
        var b = Build("issuer.example:8443", "/b", "origin.example");

        CollectionAssert.AreEqual(a1.Encode(), a2.Encode());
        CollectionAssert.AreNotEqual(a1.RedemptionContext.ToArray(), b.RedemptionContext.ToArray());
        CollectionAssert.AreNotEqual(a1.ComputeDigest(), b.ComputeDigest());
        CollectionAssert.AreEqual(SHA256.HashData(Encoding.UTF8.GetBytes("/a")), a1.RedemptionContext.ToArray());
        Assert.AreEqual("issuer.example:8443", a1.IssuerName);
        Assert.AreEqual((ushort)2, a1.TokenType);
    }

    [TestMethod]
    public void TryBuild_TheHost_IsLowerCasedAndKeepsItsPort()
    {
        Assert.AreEqual("127.0.0.1:8080", Build("a", "/", "127.0.0.1:8080").OriginInfo);
        Assert.AreEqual("[::1]:80", Build("a", "/", "[::1]:80").OriginInfo);
        Assert.AreEqual("host.example", Build("a", "/", "HOST.example").OriginInfo);
        Assert.AreEqual(string.Empty, Build("a", "/", "").OriginInfo);
    }

    [TestMethod]
    public void TryBuild_ANameThatIsNotAServerName_IsRefused()
    {
        foreach (var (issuer, host) in new[] { ("", "h"), ("user@a", "h"), ("a/b", "h"), ("a b", "h"), ("é", "h"), (new string('a', 261), "h"), ("a", "u@h"), ("a", new string('h', 261)) })
        {
            Assert.IsFalse(TokenChallengeBuilder.TryBuild(issuer, "/", host, out var challenge));
            Assert.IsNull(challenge);
        }
    }

    [TestMethod]
    public void TryBuild_ANullArgument_Throws()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => TokenChallengeBuilder.TryBuild(null!, "/", "h", out _));
        Assert.ThrowsExactly<ArgumentNullException>(() => TokenChallengeBuilder.TryBuild("a", null!, "h", out _));
        Assert.ThrowsExactly<ArgumentNullException>(() => TokenChallengeBuilder.TryBuild("a", "/", null!, out _));
    }
}
