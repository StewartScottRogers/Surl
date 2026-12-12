namespace Surl.OpenIdProvider;

/// <summary>
/// RFC 7636 section 4 and Appendix B, whose verifier and S256 challenge are the test vector.
/// </summary>
[TestClass]
public sealed class PkceTests
{
    public const string AppendixBVerifier = "dBjftJeZ4CVP-mB92K27uhbUJU1p1r_wW1gFWFOEjXk";
    public const string AppendixBChallenge = "E9Melhoa2OwvFrEMTJguCHaoeK1t8URWbuGJSstw-cM";

    [TestMethod]
    public void Challenge_Rfc7636AppendixBVerifier_IsTheAppendixBChallenge()
    {
        Assert.AreEqual(AppendixBChallenge, Pkce.Challenge(AppendixBVerifier));
    }

    [TestMethod]
    public void Verifies_S256WithTheAppendixBPair_IsTrue_AndAnotherVerifierIsFalse()
    {
        Assert.IsTrue(Pkce.Verifies(AppendixBVerifier, AppendixBChallenge, Pkce.S256));
        Assert.IsFalse(Pkce.Verifies(new string('a', 43), AppendixBChallenge, Pkce.S256));
    }

    [TestMethod]
    public void Verifies_Plain_ComparesTheVerifierItself()
    {
        Assert.IsTrue(Pkce.Verifies(AppendixBVerifier, AppendixBVerifier, Pkce.Plain));
        Assert.IsFalse(Pkce.Verifies(AppendixBVerifier, AppendixBChallenge, Pkce.Plain));
    }

    [TestMethod]
    [DataRow(42, false)]
    [DataRow(43, true)]
    [DataRow(128, true)]
    [DataRow(129, false)]
    public void IsWellFormed_Length_Is43To128(int length, bool expected)
    {
        Assert.AreEqual(expected, Pkce.IsWellFormed(new string('a', length)));
    }

    [TestMethod]
    public void IsWellFormed_EveryUnreservedCharacter_IsAllowedAndOthersAreNot()
    {
        Assert.IsTrue(Pkce.IsWellFormed("ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789-._~"));
        Assert.IsFalse(Pkce.IsWellFormed(new string('a', 42) + "+"));
        Assert.IsFalse(Pkce.IsWellFormed(new string('a', 42) + "="));
        Assert.IsFalse(Pkce.IsWellFormed(new string('a', 42) + " "));
        foreach (var rejected in "@[`{/:")
        {
            Assert.IsFalse(Pkce.IsWellFormed(new string('a', 42) + rejected), rejected.ToString());
        }
    }
}
