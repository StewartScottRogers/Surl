namespace Surl.PrivacyPass.UnitTests;

[TestClass]
public sealed class PrivateTokenHeadersTests
{
    private static string Padded(byte[] bytes) => Convert.ToBase64String(bytes).Replace('+', '-').Replace('/', '_');

    [TestMethod]
    public void ReadChallenges_AnOddFieldWithOtherSchemesAndUnknownParameters_YieldsThePrivateTokenChallenges()
    {
        var b64 = Padded(new byte[] { 1, 2, 3, 4 });
        var field = $"Negotiate abc, Basic realm=\"a\\\"b\", Digest xyz==, PrivateToken challenge={b64}, max-age=\"7\" , unknown=1, PrivateToken challenge=\"{b64}\"";

        var read = PrivateTokenHeaders.ReadChallenges(field);

        Assert.HasCount(2, read);
        CollectionAssert.AreEqual(new byte[] { 1, 2, 3, 4 }, read[0].ChallengeBytes);
        Assert.AreEqual(7, read[0].MaxAgeSeconds);
        Assert.IsNull(read[0].TokenKey);
        Assert.IsNull(read[1].MaxAgeSeconds);
    }

    [TestMethod]
    public void ReadChallenges_ABadChallengeOrKeyOrMaxAge_IsLeftOutOrNull()
    {
        var ok = Padded(new byte[] { 9 });

        Assert.IsEmpty(PrivateTokenHeaders.ReadChallenges("PrivateToken token-key=" + ok));
        Assert.IsEmpty(PrivateTokenHeaders.ReadChallenges("PrivateToken challenge=!!!!"));
        var read = PrivateTokenHeaders.ReadChallenges($"PrivateToken challenge={ok}, token-key=!!!!, max-age=-1");
        Assert.HasCount(1, read);
        Assert.IsNull(read[0].TokenKey);
        Assert.IsNull(read[0].MaxAgeSeconds);
        var withKey = PrivateTokenHeaders.ReadChallenges($"PrivateToken challenge={ok}, token-key={ok}");
        CollectionAssert.AreEqual(new byte[] { 9 }, withKey[0].TokenKey);
    }

    [TestMethod]
    public void ReadChallenges_MalformedOrOversizedFields_GiveNoChallenges()
    {
        var tooManyChallenges = string.Join(", ", Enumerable.Range(0, 17).Select(_ => "PrivateToken challenge=AA"));
        var tooManyParameters = "PrivateToken " + string.Join(", ", Enumerable.Range(0, 17).Select(i => $"p{i}=1"));

        foreach (var field in new[]
        {
            new string('a', 16385), "\"", "challenge=AA", "PrivateToken challenge=\"AA", "PrivateToken challenge=",
            "PrivateToken challenge= AA", "PrivateToken challenge==AA", tooManyChallenges, tooManyParameters,
        })
        {
            Assert.IsEmpty(PrivateTokenHeaders.ReadChallenges(field), field);
        }

        Assert.IsEmpty(PrivateTokenHeaders.ReadChallenges(""));
        Assert.IsEmpty(PrivateTokenHeaders.ReadChallenges(" , ,"));
        Assert.ThrowsExactly<ArgumentNullException>(() => PrivateTokenHeaders.ReadChallenges(null!));
    }

    [TestMethod]
    public void TryReadAuthorization_QuotedUnquotedPaddedAndUnpadded_AreAllRead()
    {
        var bytes = new byte[354];
        bytes[0] = 7;
        var padded = Padded(bytes);
        var unpadded = padded.TrimEnd('=');

        foreach (var field in new[] { $"PrivateToken token=\"{padded}\"", $"privatetoken token={unpadded}", $"PrivateToken x=1, token=\"{unpadded}\"" })
        {
            Assert.IsTrue(PrivateTokenHeaders.TryReadAuthorization(field, out var read), field);
            CollectionAssert.AreEqual(bytes, read);
        }
    }

    [TestMethod]
    public void TryReadAuthorization_Anything_Else_IsRefused()
    {
        var tooLong = Padded(new byte[400]);

        foreach (var field in new[] { "", "Bearer abc", "PrivateToken", "PrivateToken other=AA", "PrivateToken token=!!!", $"PrivateToken token={tooLong}", new string('a', 16385) })
        {
            Assert.IsFalse(PrivateTokenHeaders.TryReadAuthorization(field, out var read), field);
            Assert.IsEmpty(read);
        }

        Assert.ThrowsExactly<ArgumentNullException>(() => PrivateTokenHeaders.TryReadAuthorization(null!, out _));
    }

    [TestMethod]
    public void Format_NullAndNegativeArguments_Throw()
    {
        var key = TestKeys.RfcTokenKey;
        Assert.IsTrue(TokenChallengeBuilder.TryBuild("a", "/", "", out var challenge));

        Assert.ThrowsExactly<ArgumentNullException>(() => PrivateTokenHeaders.FormatChallenge(null!, key));
        Assert.ThrowsExactly<ArgumentNullException>(() => PrivateTokenHeaders.FormatChallenge(challenge!, null!));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => PrivateTokenHeaders.FormatChallenge(challenge!, key, -1));
        Assert.ThrowsExactly<ArgumentNullException>(() => PrivateTokenHeaders.FormatAuthorization((Token)null!));
        Assert.StartsWith("PrivateToken challenge=\"", PrivateTokenHeaders.FormatChallenge(challenge!, key));
    }
}
