using Surl.Protocol.Abstractions;

namespace Surl.Cli;

/// <summary>The Privacy Pass options read into <see cref="SurlCommandLine"/> and their refusals (ADR-0224 decisions 2, 3 and 7, BL-2750).</summary>
[TestClass]
public sealed class PrivacyPassOptionTests
{
    private const string HttpUrl = "http://127.0.0.1:0/";

    private static CommandLineParseResult Parse(params string[] arguments) => CommandLineParser.Parse(arguments);

    private static void AssertRefusedAtStart(string expectedMessage, params string[] arguments)
    {
        var result = Parse(arguments);

        Assert.IsNotNull(result.Failure, "the line was served");
        Assert.AreEqual(SurlExitCode.FailedInit, result.Failure.ExitCode);
        Assert.AreEqual(expectedMessage, result.Failure.Message);
    }

    private static void AssertRefusedAsRead(string optionName, string reason, params string[] arguments)
    {
        var result = Parse(arguments);

        Assert.IsNotNull(result.Failure, "the line was served");
        Assert.AreEqual(SurlExitCode.FailedInit, result.Failure.ExitCode);
        Assert.AreEqual($"option {optionName}: {reason}", result.Failure.Message);
    }

    [TestMethod]
    public void NoOption_LeavesEveryMemberOff()
    {
        var commandLine = Parse(HttpUrl).CommandLine!;

        Assert.IsFalse(commandLine.PrivacyPassIssuer);
        Assert.IsNull(commandLine.PrivacyPassIssuerPath);
        Assert.IsNull(commandLine.PrivacyPassIssuerName);
        Assert.IsNull(commandLine.PrivacyPassKeyFile);
        Assert.IsNull(commandLine.PrivacyPassTokenKeyFile);
        Assert.IsNull(commandLine.PrivacyPassSeed);
        Assert.IsEmpty(commandLine.RequirePrivateTokenPaths);
    }

    [TestMethod]
    public void IssuerAndOriginTogether_AreRead()
    {
        var commandLine = Parse("--privacy-pass-issuer", "--privacy-pass-issuer-path", "/tokens", "--privacy-pass-issuer-name", "Issuer.Example:8443", "--privacy-pass-seed", "7", "--require-private-token", "/hello.txt", "--require-private-token", "/private/", HttpUrl).CommandLine!;

        Assert.IsTrue(commandLine.PrivacyPassIssuer);
        Assert.AreEqual("/tokens", commandLine.PrivacyPassIssuerPath);
        Assert.AreEqual("Issuer.Example:8443", commandLine.PrivacyPassIssuerName);
        Assert.AreEqual(7L, commandLine.PrivacyPassSeed);
        CollectionAssert.AreEqual(new[] { "/hello.txt", "/private/" }, commandLine.RequirePrivateTokenPaths.ToArray());
    }

    [TestMethod]
    public void IssuerWithAKeyFile_IsRead()
    {
        var commandLine = Parse("--privacy-pass-issuer", "--privacy-pass-key", "issuer.pem", HttpUrl).CommandLine!;

        Assert.AreEqual("issuer.pem", commandLine.PrivacyPassKeyFile);
    }

    [TestMethod]
    public void OriginOverAnIssuerElsewhere_IsRead()
    {
        var commandLine = Parse("--privacy-pass-token-key", "token-key.pem", "--privacy-pass-issuer-name", "issuer.example", "--require-private-token", "/a", HttpUrl).CommandLine!;

        Assert.AreEqual("token-key.pem", commandLine.PrivacyPassTokenKeyFile);
        Assert.IsFalse(commandLine.PrivacyPassIssuer);
    }

    [TestMethod]
    public void Issuer_CanBeTurnedOffAgain() =>
        Assert.IsFalse(Parse("--privacy-pass-issuer", "--no-privacy-pass-issuer", HttpUrl).CommandLine!.PrivacyPassIssuer);

    [TestMethod]
    public void Issuer_WithAnOriginPathThatDoesNotCoverItsPaths_IsAccepted() =>
        Assert.IsNotNull(Parse("--privacy-pass-issuer", "--require-private-token", "/privacy-pass/other", HttpUrl).CommandLine);

    [TestMethod]
    public void OptionRows_AreInTheirCategoriesAndOnlyTheSeedLoosens()
    {
        foreach (var name in new[] { "privacy-pass-issuer", "privacy-pass-issuer-path", "privacy-pass-issuer-name", "privacy-pass-key", "privacy-pass-token-key", "privacy-pass-seed", "require-private-token" })
        {
            var option = CommandLineOptions.All.Single(row => row.LongName == name);
            CollectionAssert.IsSubsetOf(new[] { "auth", "http" }, option.Help.Categories.ToArray(), name);
            Assert.AreEqual(name is "privacy-pass-seed", option.Help.Categories.Contains("testing"), name);
            Assert.AreEqual(name is "privacy-pass-seed", option.Help.Categories.Contains("security"), name);
            Assert.AreEqual(name is "privacy-pass-seed", option.Help.Explanation is not null, name);
            Assert.AreEqual(name is "privacy-pass-key", option.ArgumentHoldsSecret, name);
        }
    }

    [TestMethod]
    [DataRow("--privacy-pass-issuer-path", "tokens")]
    [DataRow("--privacy-pass-issuer-path", "/a?b")]
    [DataRow("--privacy-pass-issuer-path", "/a#b")]
    [DataRow("--privacy-pass-issuer-path", "/a b")]
    [DataRow("--privacy-pass-issuer-path", "/a\\b")]
    [DataRow("--privacy-pass-issuer-path", "/a/../b")]
    [DataRow("--privacy-pass-issuer-path", "/aé")]
    [DataRow("--privacy-pass-issuer-path", "")]
    [DataRow("--require-private-token", "hello.txt")]
    [DataRow("--require-private-token", "/a/../b")]
    public void BadPath_IsRefusedAsRead(string option, string value) =>
        AssertRefusedAsRead(option, PrivacyPassOptionReader.BadPath, "--privacy-pass-issuer", option, value, HttpUrl);

    [TestMethod]
    public void OverlongPath_IsRefusedAsRead() =>
        AssertRefusedAsRead("--require-private-token", PrivacyPassOptionReader.BadPath, "--require-private-token", "/" + new string('a', PrivacyPassOptionReader.MaxLength), HttpUrl);

    [TestMethod]
    [DataRow("")]
    [DataRow("a b")]
    [DataRow("a/b")]
    [DataRow("a@b")]
    public void BadIssuerName_IsRefusedAsRead(string name) =>
        AssertRefusedAsRead("--privacy-pass-issuer-name", PrivacyPassOptionReader.BadIssuerName, "--privacy-pass-issuer-name", name, HttpUrl);

    [TestMethod]
    public void OverlongIssuerName_IsRefusedAsRead() =>
        AssertRefusedAsRead("--privacy-pass-issuer-name", PrivacyPassOptionReader.BadIssuerName, "--privacy-pass-issuer-name", new string('a', PrivacyPassOptionReader.MaxLength + 1), HttpUrl);

    [TestMethod]
    public void NotANumberSeed_IsRefusedAsRead() =>
        AssertRefusedAsRead("--privacy-pass-seed", OptionArgumentReader.NotANumber, "--privacy-pass-issuer", "--privacy-pass-seed", "x", HttpUrl);

    [TestMethod]
    [DataRow("/a", "/a")]
    [DataRow("/a/", "/a/b")]
    [DataRow("/a/b", "/a/")]
    [DataRow("/", "/a")]
    public void OverlappingPaths_AreRefusedAsRead(string first, string second) =>
        AssertRefusedAsRead("--require-private-token", PrivacyPassOptionReader.PathOverlaps, "--privacy-pass-issuer", "--require-private-token", first, "--require-private-token", second, HttpUrl);

    [TestMethod]
    public void PathsThatOnlyShareAPrefixOfText_AreNotOverlapping()
    {
        var commandLine = Parse("--privacy-pass-issuer", "--require-private-token", "/a/", "--require-private-token", "/ab", "--require-private-token", "/b", HttpUrl).CommandLine!;

        Assert.HasCount(3, commandLine.RequirePrivateTokenPaths);
    }

    [TestMethod]
    public void SixtyFourPaths_AreAccepted_AndTheSixtyFifthIsRefused()
    {
        var arguments = new List<string> { "--privacy-pass-issuer" };
        for (var index = 0; index < PrivacyPassOptionReader.MaxRequiredPaths; index++)
        {
            arguments.AddRange(["--require-private-token", "/p" + index]);
        }

        arguments.Add(HttpUrl);
        Assert.HasCount(PrivacyPassOptionReader.MaxRequiredPaths, Parse([.. arguments]).CommandLine!.RequirePrivateTokenPaths);

        arguments.InsertRange(arguments.Count - 1, ["--require-private-token", "/extra"]);
        AssertRefusedAsRead("--require-private-token", PrivacyPassOptionReader.TooManyPaths, [.. arguments]);
    }

    [TestMethod]
    public void IssuerPath_WithoutTheIssuer_IsRefused() =>
        AssertRefusedAtStart(PrivacyPassOptionReader.IssuerPathNeedsIssuer, "--privacy-pass-issuer-path", "/tokens", HttpUrl);

    [TestMethod]
    public void Key_WithoutTheIssuer_IsRefused() =>
        AssertRefusedAtStart(PrivacyPassOptionReader.KeyNeedsIssuer, "--privacy-pass-key", "issuer.pem", HttpUrl);

    [TestMethod]
    public void Seed_WithoutTheIssuer_IsRefused() =>
        AssertRefusedAtStart(PrivacyPassOptionReader.SeedNeedsIssuer, "--privacy-pass-seed", "7", HttpUrl);

    [TestMethod]
    public void IssuerName_WithNeitherIssuerNorOrigin_IsRefused() =>
        AssertRefusedAtStart(PrivacyPassOptionReader.NameNeedsIssuerOrOrigin, "--privacy-pass-issuer-name", "issuer.example", HttpUrl);

    [TestMethod]
    public void TokenKey_WithNoOriginPath_IsRefused() =>
        AssertRefusedAtStart(PrivacyPassOptionReader.TokenKeyNeedsOrigin, "--privacy-pass-token-key", "token-key.pem", HttpUrl);

    [TestMethod]
    public void RequiredPath_WithNoKeySource_IsRefused() =>
        AssertRefusedAtStart(PrivacyPassOptionReader.RequireNeedsKeySource, "--require-private-token", "/a", HttpUrl);

    [TestMethod]
    public void Key_WithASeed_IsRefused() =>
        AssertRefusedAtStart(PrivacyPassOptionReader.KeyWithSeed, "--privacy-pass-issuer", "--privacy-pass-key", "issuer.pem", "--privacy-pass-seed", "7", HttpUrl);

    [TestMethod]
    public void TokenKey_WithTheIssuer_IsRefused() =>
        AssertRefusedAtStart(PrivacyPassOptionReader.TokenKeyWithIssuer, "--privacy-pass-issuer", "--privacy-pass-token-key", "token-key.pem", "--require-private-token", "/a", HttpUrl);

    [TestMethod]
    public void IssuerPath_ThatIsTheDirectorys_IsRefused() =>
        AssertRefusedAtStart(PrivacyPassOptionReader.IssuerPathIsDirectory, "--privacy-pass-issuer", "--privacy-pass-issuer-path", PrivacyPassOptionReader.DirectoryPath, HttpUrl);

    [TestMethod]
    [DataRow("/")]
    [DataRow("/privacy-pass/")]
    [DataRow("/.well-known/")]
    [DataRow("/privacy-pass/token-request")]
    [DataRow("/.well-known/private-token-issuer-directory")]
    public void RequiredPath_CoveringAnIssuerPath_IsRefused(string path) =>
        AssertRefusedAtStart(PrivacyPassOptionReader.RequireOverlapsIssuer, "--privacy-pass-issuer", "--require-private-token", path, HttpUrl);

    [TestMethod]
    public void RequiredPath_CoveringAChosenIssuerPath_IsRefused() =>
        AssertRefusedAtStart(PrivacyPassOptionReader.RequireOverlapsIssuer, "--privacy-pass-issuer", "--privacy-pass-issuer-path", "/tokens/new", "--require-private-token", "/tokens/", HttpUrl);

    [TestMethod]
    public void RequiredPath_BesideAnOriginElsewhere_MayHoldTheIssuersDefaultPath() =>
        Assert.IsNotNull(Parse("--privacy-pass-token-key", "k.pem", "--require-private-token", "/privacy-pass/token-request", HttpUrl).CommandLine);

    [TestMethod]
    public void Refusals_NeverEchoAKeyFilePathOrASeed()
    {
        var result = Parse("--privacy-pass-issuer", "--privacy-pass-key", "secret-key-file.pem", "--privacy-pass-seed", "424242", HttpUrl);

        Assert.DoesNotContain("secret-key-file", result.Failure!.Message);
        Assert.DoesNotContain("424242", result.Failure.Message);
    }
}
