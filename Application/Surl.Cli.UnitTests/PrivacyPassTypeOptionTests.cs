using Surl.Protocol.Abstractions;

namespace Surl.Cli;

/// <summary><c>--privacy-pass-type</c> and <c>--privacy-pass-voprf-key</c> (ADR-0224 decisions 2 and 3, BL-2812): what they are read into and what they are refused with.</summary>
[TestClass]
public sealed class PrivacyPassTypeOptionTests
{
    private const string HttpUrl = "http://127.0.0.1:0/";

    private static CommandLineParseResult Parse(params string[] arguments) => CommandLineParser.Parse(arguments);

    private static void AssertRefused(string expectedMessage, params string[] arguments)
    {
        var result = Parse(arguments);

        Assert.IsNotNull(result.Failure, "the line was served");
        Assert.AreEqual(SurlExitCode.FailedInit, result.Failure.ExitCode);
        Assert.AreEqual(expectedMessage, result.Failure.Message);
    }

    [TestMethod]
    public void NoOption_LeavesNoTypeAndNoKeyFile()
    {
        var commandLine = Parse(HttpUrl).CommandLine!;

        Assert.IsEmpty(commandLine.PrivacyPassTypes);
        Assert.IsNull(commandLine.PrivacyPassVoprfKeyFile);
    }

    [TestMethod]
    public void Types_AreReadAndOneGivenTwiceIsKeptOnceAtItsLastPlace()
    {
        var commandLine = Parse("--privacy-pass-issuer", "--privacy-pass-type", "2", "--privacy-pass-type", "1", "--privacy-pass-type", "2", HttpUrl).CommandLine!;

        CollectionAssert.AreEqual(new[] { 1, 2 }, commandLine.PrivacyPassTypes.ToArray());
    }

    [TestMethod]
    public void TypeOne_WithTheIssuerAndAKeyFile_IsRead()
    {
        var commandLine = Parse("--privacy-pass-issuer", "--privacy-pass-type", "1", "--privacy-pass-voprf-key", "k.txt", "--require-private-token", "/a", HttpUrl).CommandLine!;

        Assert.AreEqual("k.txt", commandLine.PrivacyPassVoprfKeyFile);
    }

    [TestMethod]
    public void TypeTwo_BesideAnOriginElsewhere_IsAccepted() =>
        Assert.IsNotNull(Parse("--privacy-pass-type", "2", "--privacy-pass-token-key", "k.pem", "--require-private-token", "/a", HttpUrl).CommandLine);

    [TestMethod]
    [DataRow("0")]
    [DataRow("3")]
    [DataRow("one")]
    [DataRow("")]
    public void ABadType_IsRefusedAsRead(string value)
    {
        var result = Parse("--privacy-pass-issuer", "--privacy-pass-type", value, HttpUrl);

        Assert.AreEqual(SurlExitCode.FailedInit, result.Failure!.ExitCode);
        Assert.AreEqual("option --privacy-pass-type: " + PrivacyPassOptionReader.BadTokenType, result.Failure.Message);
    }

    [TestMethod]
    public void TypeOne_WithoutTheIssuer_IsRefused() =>
        AssertRefused(PrivacyPassOptionReader.TypeOneNeedsIssuer, "--privacy-pass-type", "1", "--require-private-token", "/a", HttpUrl);

    [TestMethod]
    public void TypeOne_WithATokenKey_IsRefused() =>
        AssertRefused(PrivacyPassOptionReader.TokenKeyWithTypeOne, "--privacy-pass-issuer", "--privacy-pass-type", "1", "--privacy-pass-token-key", "k.pem", "--require-private-token", "/a", HttpUrl);

    [TestMethod]
    public void AType_WithNeitherTheIssuerNorAnOriginPath_IsRefused() =>
        AssertRefused(PrivacyPassOptionReader.TypeNeedsIssuerOrOrigin, "--privacy-pass-type", "2", HttpUrl);

    [TestMethod]
    public void VoprfKey_WithoutTypeOne_IsRefused()
    {
        AssertRefused(PrivacyPassOptionReader.VoprfKeyNeedsTypeOne, "--privacy-pass-issuer", "--privacy-pass-voprf-key", "k.txt", HttpUrl);
        AssertRefused(PrivacyPassOptionReader.VoprfKeyNeedsTypeOne, "--privacy-pass-issuer", "--privacy-pass-type", "2", "--privacy-pass-voprf-key", "k.txt", HttpUrl);
    }

    [TestMethod]
    public void VoprfKey_WithASeed_IsRefusedWithoutEchoingEither()
    {
        var result = Parse("--privacy-pass-issuer", "--privacy-pass-type", "1", "--privacy-pass-voprf-key", "secret-voprf-file.txt", "--privacy-pass-seed", "424242", HttpUrl);

        Assert.AreEqual(PrivacyPassOptionReader.VoprfKeyWithSeed, result.Failure!.Message);
        Assert.DoesNotContain("secret-voprf-file", result.Failure.Message);
        Assert.DoesNotContain("424242", result.Failure.Message);
    }

    [TestMethod]
    public void RsaKey_WhenTypeTwoIsLeftOut_IsRefused() =>
        AssertRefused(PrivacyPassOptionReader.KeyNeedsTypeTwo, "--privacy-pass-issuer", "--privacy-pass-type", "1", "--privacy-pass-key", "k.pem", HttpUrl);

    [TestMethod]
    public void RsaKey_WithTypeTwoAmongTheTypes_IsAccepted() =>
        Assert.IsNotNull(Parse("--privacy-pass-issuer", "--privacy-pass-type", "1", "--privacy-pass-type", "2", "--privacy-pass-key", "k.pem", HttpUrl).CommandLine);

    [TestMethod]
    public void OptionRows_AreInTheirCategoriesAndTheKeyHoldsASecret()
    {
        foreach (var name in new[] { "privacy-pass-type", "privacy-pass-voprf-key" })
        {
            var option = CommandLineOptions.All.Single(row => row.LongName == name);
            CollectionAssert.IsSubsetOf(new[] { "auth", "http" }, option.Help.Categories.ToArray(), name);
            Assert.IsFalse(option.Help.Categories.Contains("security"), name);
            Assert.IsNull(option.Help.Explanation, name);
            Assert.AreEqual(name is "privacy-pass-voprf-key", option.ArgumentHoldsSecret, name);
        }
    }
}
