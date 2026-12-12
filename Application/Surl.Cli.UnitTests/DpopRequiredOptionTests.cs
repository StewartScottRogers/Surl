using Surl.Protocol.Abstractions;

namespace Surl.Cli;

/// <summary>The <c>--dpop-required</c> option read into <see cref="SurlCommandLine"/> and its refusal (ADR-0223 decision 2, BL-2741).</summary>
[TestClass]
public sealed class DpopRequiredOptionTests
{
    private const string HttpUrl = "http://127.0.0.1:0/";

    private static CommandLineParseResult Parse(params string[] arguments) => CommandLineParser.Parse(arguments);

    private static void AssertRefused(CommandLineParseResult result)
    {
        Assert.IsNotNull(result.Failure, "the line was served");
        Assert.AreEqual(SurlExitCode.FailedInit, result.Failure.ExitCode);
        Assert.AreEqual(DpopOptionReader.NeedsAToken, result.Failure.Message);
    }

    [TestMethod]
    public void NoOption_IsOff() => Assert.IsFalse(Parse(HttpUrl).CommandLine!.DpopRequired);

    [TestMethod]
    public void Option_WithABearerTokenAccount_TurnsItOn() =>
        Assert.IsTrue(Parse("--user", ":t0ken", "--dpop-required", HttpUrl).CommandLine!.DpopRequired);

    [TestMethod]
    public void Option_WithAUserFile_IsAcceptedBecauseTheFileMayHoldATokenRead_AtStart() =>
        Assert.IsTrue(Parse("--user-file", "users.txt", "--dpop-required", HttpUrl).CommandLine!.DpopRequired);

    [TestMethod]
    public void Option_WithAnOAuth2Client_IsAccepted() =>
        Assert.IsTrue(Parse("--oauth2-client", "id:secret", "--oauth2-allow-http", "--dpop-required", HttpUrl).CommandLine!.DpopRequired);

    [TestMethod]
    public void Option_WithAnOAuth2PublicClient_IsAccepted() =>
        Assert.IsTrue(Parse("--oauth2-public-client", "app", "--oauth2-allow-http", "--dpop-required", HttpUrl).CommandLine!.DpopRequired);

    [TestMethod]
    public void Option_CanBeTurnedOffAgain() =>
        Assert.IsFalse(Parse("--dpop-required", "--no-dpop-required", HttpUrl).CommandLine!.DpopRequired);

    [TestMethod]
    public void Option_WithNoTokenConfigured_IsRefusedWithExitCodeTwo() => AssertRefused(Parse("--dpop-required", HttpUrl));

    [TestMethod]
    public void Option_WithOnlyAPasswordAccount_IsRefused() => AssertRefused(Parse("--user", "alice:secret", "--dpop-required", HttpUrl));

    [TestMethod]
    public void Refusal_NeverEchoesAPassword()
    {
        var result = Parse("--user", "alice:hunter2-secret", "--dpop-required", HttpUrl);

        Assert.DoesNotContain("hunter2-secret", result.Failure!.Message);
    }

    [TestMethod]
    public void Option_IsInTheAuthAndHttpCategoriesAndLoosensNothing()
    {
        var option = CommandLineOptions.All.Single(row => row.LongName == "dpop-required");

        CollectionAssert.AreEquivalent(new[] { "auth", "http" }, option.Help.Categories.ToArray());
        Assert.IsNull(option.Help.Explanation);
    }
}
