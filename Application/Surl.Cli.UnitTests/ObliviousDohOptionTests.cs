using Surl.Protocol.Abstractions;

namespace Surl.Cli;

/// <summary>The <c>--odoh-*</c> options read into <see cref="SurlCommandLine"/> and their refusals (ADR-0222 decision 6, BL-2734).</summary>
[TestClass]
public sealed class ObliviousDohOptionTests
{
    private const string DnsUrl = "dns://127.0.0.1:0/";

    private static CommandLineParseResult Parse(params string[] arguments) => CommandLineParser.Parse(arguments, ["dns"]);

    private static string[] Doh(params string[] options) => ["--dns-transport", "https", .. options, DnsUrl];

    private static void AssertRefused(CommandLineParseResult result, SurlExitCode exitCode, string text)
    {
        Assert.IsNotNull(result.Failure, "the line was served");
        Assert.AreEqual(exitCode, result.Failure.ExitCode);
        Assert.AreEqual(text, result.Failure.Message);
    }

    [TestMethod]
    public void NoOption_HasTheDefaults()
    {
        var line = Parse(DnsUrl).CommandLine!;

        Assert.IsFalse(line.OdohTarget);
        Assert.IsFalse(line.OdohProxy);
        Assert.IsNull(line.OdohKeyFile);
        Assert.IsNull(line.OdohSeed);
        Assert.IsFalse(line.OdohProxyInsecure);
    }

    [TestMethod]
    public void TargetAndProxy_AreFlagsThatTurnEachOn()
    {
        var line = Parse(Doh("--odoh-target", "--odoh-proxy")).CommandLine!;

        Assert.IsTrue(line.OdohTarget);
        Assert.IsTrue(line.OdohProxy);
    }

    [TestMethod]
    public void KeyAndSeed_AreKeptAsGivenWithTheTarget()
    {
        var line = Parse(Doh("--odoh-target", "--odoh-key", "odoh.key", "--odoh-seed", "42")).CommandLine!;

        Assert.AreEqual("odoh.key", line.OdohKeyFile);
        Assert.AreEqual(42L, line.OdohSeed);
    }

    [TestMethod]
    public void ProxyInsecure_IsAcceptedWithTheProxy() =>
        Assert.IsTrue(Parse(Doh("--odoh-proxy", "--odoh-proxy-insecure")).CommandLine!.OdohProxyInsecure);

    [TestMethod]
    public void TargetCanBeTurnedOffAgain() =>
        Assert.IsFalse(Parse(Doh("--odoh-target", "--no-odoh-target")).CommandLine!.OdohTarget);

    [TestMethod]
    public void TheDohTransportMayBeOneOfSeveral() =>
        Assert.IsTrue(Parse("--dns-transport", "udp,https", "--odoh-target", DnsUrl).CommandLine!.OdohTarget);

    [TestMethod]
    public void ExtensionsOff_IsUnsupportedProtocolNamingNothingAboutTheSwitch() =>
        AssertRefused(
            CommandLineParser.Parse(Doh("--odoh-target"), []),
            SurlExitCode.UnsupportedProtocol,
            "(1) Protocol \"dns\" not supported");

    [TestMethod]
    public void NoDnsListenUrl_IsRefusedNamingTheFirstOption() =>
        AssertRefused(
            Parse("--dns-transport", "https", "--odoh-proxy", "http://127.0.0.1:0/"),
            SurlExitCode.FailedInit,
            "(2) --odoh-proxy: needs a dns listen URL that serves https (--dns-transport https)");

    [TestMethod]
    public void DnsListenUrlWithoutTheHttpsTransport_IsRefused() =>
        AssertRefused(
            Parse("--odoh-target", DnsUrl),
            SurlExitCode.FailedInit,
            "(2) --odoh-target: needs a dns listen URL that serves https (--dns-transport https)");

    [TestMethod]
    [DataRow("--odoh-key", "k.key", "--odoh-key")]
    [DataRow("--odoh-seed", "7", "--odoh-seed")]
    [DataRow("--odoh-proxy-insecure", null, "--odoh-proxy-insecure")]
    public void EachOptionWithoutAServedListenUrl_NamesItself(string option, string? value, string named)
    {
        string[] arguments = value is null ? [option, "http://127.0.0.1:0/"] : [option, value, "http://127.0.0.1:0/"];

        AssertRefused(Parse(arguments), SurlExitCode.FailedInit, $"(2) {named}: needs a dns listen URL that serves https (--dns-transport https)");
    }

    [TestMethod]
    public void KeyWithoutTheTarget_IsRefusedWithoutTheFileName() =>
        AssertRefused(Parse(Doh("--odoh-key", "secret-name.key")), SurlExitCode.FailedInit, "(2) --odoh-key: needs --odoh-target");

    [TestMethod]
    public void SeedWithoutTheTarget_IsRefused() =>
        AssertRefused(Parse(Doh("--odoh-seed", "5")), SurlExitCode.FailedInit, "(2) --odoh-seed: needs --odoh-target");

    [TestMethod]
    public void InsecureWithoutTheProxy_IsRefused() =>
        AssertRefused(Parse(Doh("--odoh-target", "--odoh-proxy-insecure")), SurlExitCode.FailedInit, "(2) --odoh-proxy-insecure: needs --odoh-proxy");

    [TestMethod]
    public void KeyGivenTwice_IsRefusedWithoutEchoingTheFile() =>
        AssertRefused(
            Parse(Doh("--odoh-target", "--odoh-key", "a.key", "--odoh-key", "b.key")),
            SurlExitCode.FailedInit,
            "option --odoh-key: was given twice");

    [TestMethod]
    public void SeedGivenTwice_IsRefused() =>
        AssertRefused(
            Parse(Doh("--odoh-target", "--odoh-seed", "1", "--odoh-seed", "2")),
            SurlExitCode.FailedInit,
            "option --odoh-seed: was given twice");

    [TestMethod]
    [DataRow("-1")]
    [DataRow("abc")]
    [DataRow("")]
    public void ABadSeed_IsRefused(string seed) =>
        Assert.AreEqual(SurlExitCode.FailedInit, Parse(Doh("--odoh-target", "--odoh-seed", seed)).Failure!.ExitCode);

    [TestMethod]
    public void TheKeyOptionRowHoldsASecretAndLoosensNothing()
    {
        Assert.IsTrue(CommandLineOptions.TryFindLong("odoh-key", out var option));
        Assert.IsTrue(option.ArgumentHoldsSecret);
        Assert.IsNull(option.Help.Explanation);
    }

    [TestMethod]
    public void TheTwoLooseningOptions_AreInSecurityAndExplained()
    {
        foreach (var name in new[] { "odoh-seed", "odoh-proxy-insecure" })
        {
            Assert.IsTrue(CommandLineOptions.TryFindLong(name, out var option));
            CollectionAssert.Contains(option.Help.Categories.ToArray(), "security");
            Assert.IsFalse(string.IsNullOrWhiteSpace(option.Help.Explanation));
        }
    }

    [TestMethod]
    public void IsGivenOnce_IsTheKeyAndTheSeedOnly()
    {
        Assert.IsTrue(ObliviousDohOptionReader.IsGivenOnce("odoh-key"));
        Assert.IsTrue(ObliviousDohOptionReader.IsGivenOnce("odoh-seed"));
        Assert.IsFalse(ObliviousDohOptionReader.IsGivenOnce("odoh-target"));
    }
}
