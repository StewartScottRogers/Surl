using Surl.PrivacyPass;

namespace Surl.Protocol.Http;

/// <summary><see cref="PrivacyPassOriginRequirement.Check"/> sends a token to the checker of its own type (BL-2812).</summary>
public sealed partial class PrivacyPassOriginTests
{
    private static Dictionary<ushort, TokenChallenge> ChallengesByType()
    {
        Assert.IsTrue(TokenChallengeBuilder.TryBuild(BlindRsaTokenFormat.TokenType, Host, Path, Host, out var typeTwo));

        return new() { [BlindRsaTokenFormat.TokenType] = typeTwo!, [VoprfTokenFormat.TokenType] = VoprfChallengeFor() };
    }

    [TestMethod]
    public void Check_ATokenTooShortToNameItsType_GoesToTheOnlyCheckerTheOriginHas()
    {
        var challenges = ChallengesByType();

        var voprfOnly = VoprfOrigin().Check(new byte[1], challenges);
        var blindRsaOnly = new PrivacyPassOriginRequirement(Issuer.TokenKey, null, [Path]).Check(new byte[1], challenges);

        Assert.AreEqual(TokenCheckResult.Malformed, voprfOnly);
        Assert.AreEqual(TokenCheckResult.Malformed, blindRsaOnly);
    }

    [TestMethod]
    public void Check_ATokenOfAnUnnamedTypeAtAnOriginWithBothCheckers_GoesToTheBlindRsaChecker()
    {
        var both = VoprfOrigin(alsoBlindRsa: true);

        Assert.AreEqual(TokenCheckResult.Malformed, both.Check(new byte[1], ChallengesByType()));
        Assert.AreEqual(TokenCheckResult.Malformed, both.Check(new byte[] { 0, 3 }, ChallengesByType()));
    }
}
