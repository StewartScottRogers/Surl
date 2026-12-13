using Surl.Protocol.Abstractions;

namespace Surl.Cli;

/// <summary>The DPoP options that shape <c>--dpop-required</c>, read into <see cref="SurlCommandLine"/> with their refusals (ADR-0223 decision 2, BL-2885).</summary>
[TestClass]
public sealed class DpopShapingOptionTests
{
    private const string HttpUrl = "http://127.0.0.1:0/";
    private static readonly string Jkt = new('A', 43);

    private static CommandLineParseResult Parse(params string[] arguments) => CommandLineParser.Parse([.. arguments, HttpUrl]);

    private static CommandLineParseResult ParseWithToken(params string[] arguments) => CommandLineParser.Parse(["--user", ":t0ken", "--dpop-required", .. arguments, HttpUrl]);

    private static void AssertRefusedAs(CommandLineParseResult result, string message)
    {
        Assert.IsNotNull(result.Failure, "the line was served");
        Assert.AreEqual(SurlExitCode.FailedInit, result.Failure.ExitCode);
        Assert.AreEqual(message, result.Failure.Message);
    }

    [TestMethod]
    public void NoOption_LeavesEveryShapeAtItsDefault()
    {
        var line = Parse().CommandLine!;

        Assert.IsEmpty(line.DpopBind);
        Assert.IsFalse(line.DpopNonce);
        Assert.IsNull(line.DpopNonceLifetimeSeconds);
        Assert.IsNull(line.DpopIatWindowSeconds);
        Assert.IsEmpty(line.DpopAlgorithms);
        Assert.IsNull(line.DpopSeed);
    }

    [TestMethod]
    public void EveryOption_WithTheRequirement_IsRead()
    {
        var line = ParseWithToken("--dpop-bind", Jkt, "--dpop-bind", Jkt, "--dpop-bind", "x-_0123456789" + new string('b', 30), "--dpop-nonce", "--dpop-nonce-lifetime", "86400",
            "--dpop-iat-window", "3600", "--dpop-alg", "RS256", "--dpop-alg", "RS256", "--dpop-alg", "ES256", "--dpop-seed", "9223372036854775807").CommandLine!;

        Assert.HasCount(2, line.DpopBind);
        Assert.IsTrue(line.DpopNonce);
        Assert.AreEqual(86400, line.DpopNonceLifetimeSeconds);
        Assert.AreEqual(3600, line.DpopIatWindowSeconds);
        CollectionAssert.AreEqual(new[] { "RS256", "ES256" }, line.DpopAlgorithms.ToArray());
        Assert.AreEqual(long.MaxValue, line.DpopSeed);
    }

    [TestMethod]
    public void Nonce_CanBeTurnedOffAgain() =>
        Assert.IsFalse(ParseWithToken("--dpop-nonce", "--no-dpop-nonce").CommandLine!.DpopNonce);

    [TestMethod]
    public void SixteenThumbprints_AreAccepted_AndTheSeventeenthIsRefused()
    {
        string[] sixteen = [.. Enumerable.Range(0, 16).SelectMany(index => new[] { "--dpop-bind", new string((char)('A' + index), 43) })];

        Assert.HasCount(16, ParseWithToken(sixteen).CommandLine!.DpopBind);
        var refused = ParseWithToken([.. sixteen, "--dpop-bind", new string('z', 43)]);

        Assert.AreEqual($"option --dpop-bind: {DpopOptionReader.TooManyThumbprints}", refused.Failure!.Message);
        Assert.AreEqual(SurlExitCode.FailedInit, refused.Failure.ExitCode);
    }

    [TestMethod]
    public void Thumbprint_NotFortyThreeBase64UrlCharacters_IsRefusedWithoutEchoingIt()
    {
        foreach (var bad in new[] { "short", new string('A', 44), new string('A', 42) + "=", new string('A', 42) + "+", new string('A', 42) + "@", new string('A', 42) + "[", new string('A', 42) + "`", new string('A', 42) + "{", new string('A', 42) + "/", new string('A', 42) + ":" })
        {
            var result = ParseWithToken("--dpop-bind", bad);

            Assert.AreEqual($"option --dpop-bind: {DpopOptionReader.BadThumbprint}", result.Failure!.Message);
        }
    }

    [TestMethod]
    public void NonceLifetime_OutsideTheRange_IsRefused()
    {
        foreach (var bad in new[] { "0", "86401", "-1", "x", "" })
        {
            Assert.AreEqual($"option --dpop-nonce-lifetime: {DpopOptionReader.BadNonceLifetime}", ParseWithToken("--dpop-nonce", "--dpop-nonce-lifetime", bad).Failure!.Message);
        }
    }

    [TestMethod]
    public void IatWindow_OutsideTheRange_IsRefused()
    {
        foreach (var bad in new[] { "0", "3601", "x" })
        {
            Assert.AreEqual($"option --dpop-iat-window: {DpopOptionReader.BadIatWindow}", ParseWithToken("--dpop-iat-window", bad).Failure!.Message);
        }
    }

    [TestMethod]
    public void Algorithm_OtherThanTheThreeInUpperCase_IsRefused()
    {
        foreach (var bad in new[] { "none", "HS256", "EdDSA", "es256", "ES384" })
        {
            Assert.AreEqual($"option --dpop-alg: {DpopOptionReader.BadAlgorithm}", ParseWithToken("--dpop-alg", bad).Failure!.Message);
        }
    }

    [TestMethod]
    public void Seed_NotANumber_IsRefused() =>
        Assert.IsNotNull(ParseWithToken("--dpop-nonce", "--dpop-seed", "-1").Failure);

    [TestMethod]
    public void OptionsNeedingTheRequirement_WithoutIt_AreRefusedInOrder()
    {
        AssertRefusedAs(Parse("--dpop-bind", Jkt), "(2) --dpop-bind: needs --dpop-required");
        AssertRefusedAs(Parse("--dpop-nonce"), "(2) --dpop-nonce: needs --dpop-required");
        AssertRefusedAs(Parse("--dpop-iat-window", "5"), "(2) --dpop-iat-window: needs --dpop-required");
        AssertRefusedAs(Parse("--dpop-alg", "ES256"), "(2) --dpop-alg: needs --dpop-required");
        AssertRefusedAs(Parse("--dpop-nonce-lifetime", "5"), "(2) --dpop-nonce-lifetime: needs --dpop-nonce");
        AssertRefusedAs(Parse("--dpop-seed", "5"), "(2) --dpop-seed: needs --dpop-nonce");
        AssertRefusedAs(Parse("--dpop-alg", "ES256", "--dpop-bind", Jkt), "(2) --dpop-bind: needs --dpop-required");
    }

    [TestMethod]
    public void LifetimeAndSeed_WithTheRequirementButNoNonce_AreRefused()
    {
        AssertRefusedAs(ParseWithToken("--dpop-nonce-lifetime", "5"), "(2) --dpop-nonce-lifetime: needs --dpop-nonce");
        AssertRefusedAs(ParseWithToken("--dpop-seed", "5"), "(2) --dpop-seed: needs --dpop-nonce");
    }

    [TestMethod]
    public void TheRequirementWithNoToken_IsRefusedBeforeTheNonceOptions() =>
        AssertRefusedAs(CommandLineParser.Parse(["--dpop-required", "--dpop-seed", "5", HttpUrl]), DpopOptionReader.NeedsAToken);

    [TestMethod]
    public void RefuseLatest_WithNoThumbprints_IsNotRefused() => Assert.IsNull(DpopOptionReader.RefuseLatest([]));

    [TestMethod]
    public void RefuseLatest_WithANullList_Throws() => Assert.ThrowsExactly<ArgumentNullException>(() => DpopOptionReader.RefuseLatest(null!));

    [TestMethod]
    public void Options_AreInTheRightCategories_AndOnlyTheSeedLoosens()
    {
        foreach (var name in new[] { "dpop-bind", "dpop-nonce", "dpop-nonce-lifetime", "dpop-iat-window", "dpop-alg" })
        {
            var option = CommandLineOptions.All.Single(row => row.LongName == name);

            CollectionAssert.AreEquivalent(new[] { "auth", "http" }, option.Help.Categories.ToArray());
            Assert.IsNull(option.Help.Explanation);
        }

        var seed = CommandLineOptions.All.Single(row => row.LongName == "dpop-seed");
        CollectionAssert.AreEquivalent(new[] { "auth", "http", "security", "testing" }, seed.Help.Categories.ToArray());
        Assert.IsNotNull(seed.Help.Explanation);
    }
}
