using Surl.Protocol.Abstractions;

namespace Surl.Cli;

/// <summary>
/// <c>--ech-key</c> and <c>--throwaway-ech-key</c> read into <see cref="SurlCommandLine"/>, on the command line
/// and in a <c>-K</c> file, and every combination and public name ADR-0240 decision 1 refuses (BL-3105).
/// </summary>
[TestClass]
public sealed class EchOptionTests
{
    private const string Url = "https://127.0.0.1:8443/";

    private const string EchKeyAndThrowaway = "option --throwaway-ech-key: cannot be used with --ech-key";

    [TestMethod]
    public void Parse_NoEchOption_HasNoEchKeyAndNoPublicName()
    {
        var commandLine = Served(Url);

        Assert.IsEmpty(commandLine.EchKeyFiles);
        Assert.IsNull(commandLine.ThrowawayEchKeyPublicName);
    }

    [TestMethod]
    public void Parse_EchKeyRepeated_KeepsEveryFileInOrder() =>
        CollectionAssert.AreEqual(
            new[] { "new.pem", "old.pem" },
            Served("--ech-key", "new.pem", "--ech-key=old.pem", Url).EchKeyFiles.ToArray());

    [TestMethod]
    public void Parse_ThrowawayEchKeyRepeated_KeepsTheLastName() =>
        Assert.AreEqual(
            "second.test",
            Served("--throwaway-ech-key", "first.test", "--throwaway-ech-key", "second.test", Url).ThrowawayEchKeyPublicName);

    [TestMethod]
    public void Parse_EchKeyInAConfigFile_ReadsEachFile() =>
        CollectionAssert.AreEqual(
            new[] { "new.pem", "old.pem" },
            ServedWithConfig("ech-key = new.pem\n--ech-key old.pem\n").EchKeyFiles.ToArray());

    [TestMethod]
    public void Parse_ThrowawayEchKeyInAConfigFile_ReadsThePublicName() =>
        Assert.AreEqual("public.test", ServedWithConfig("throwaway-ech-key = public.test\n").ThrowawayEchKeyPublicName);

    [TestMethod]
    [DataRow("--ech-key", "ech-key")]
    [DataRow("--throwaway-ech-key", "throwaway-ech-key")]
    public void Parse_EchOptionWithoutItsArgument_IsRefused(string written, string longName)
    {
        Assert.IsTrue(CommandLineOptions.TryFindLong(longName, out var option));
        Assert.IsFalse(option.Negatable);
        Assert.AreEqual(SurlExitCode.FailedInit, Refused(Url, written).ExitCode);
    }

    [TestMethod]
    public void Parse_EchKeyBlank_IsRefused() =>
        AssertRefused(["--ech-key", string.Empty, Url], $"option --ech-key: {OptionArgumentReader.Blank}");

    [TestMethod]
    [DataRow("public.test")]
    [DataRow("localhost")]
    [DataRow("a-b.C9.example")]
    [DataRow("1.2.3.test")]
    [DataRow("public.0xg")]
    [DataRow("public.1a")]
    [DataRow("0x1.test")]
    public void Parse_ThrowawayEchKeyWithAHostName_Serves(string publicName) =>
        Assert.AreEqual(publicName, Served("--throwaway-ech-key", publicName, Url).ThrowawayEchKeyPublicName);

    [TestMethod]
    [DataRow("")]
    [DataRow(".public.test")]
    [DataRow("public.test.")]
    [DataRow("public..test")]
    [DataRow("-public.test")]
    [DataRow("public-.test")]
    [DataRow("pub_lic.test")]
    [DataRow("pub lic.test")]
    [DataRow("b\u00fccher.test")]
    [DataRow("127.0.0.1")]
    [DataRow("public.123")]
    [DataRow("public.0x")]
    [DataRow("public.0x7f")]
    [DataRow("public.0X7F")]
    public void Parse_ThrowawayEchKeyWithoutAHostName_IsRefusedAsFailedInit(string publicName)
    {
        var failure = Refused("--throwaway-ech-key", publicName, Url);

        Assert.AreEqual(SurlExitCode.FailedInit, failure.ExitCode);
        Assert.AreEqual($"option --throwaway-ech-key: {OptionArgumentReader.ExpectedEchPublicName}", failure.Message);
    }

    [TestMethod]
    public void Parse_ThrowawayEchKeyWithALabelOf63Octets_ServesAndOf64IsRefused()
    {
        Assert.AreEqual(63, Served("--throwaway-ech-key", new string('a', 63), Url).ThrowawayEchKeyPublicName!.Length);
        Assert.AreEqual(SurlExitCode.FailedInit, Refused("--throwaway-ech-key", new string('a', 64) + ".test", Url).ExitCode);
    }

    [TestMethod]
    public void Parse_ThrowawayEchKeyOf254Octets_ServesAndOf255IsRefused()
    {
        var label = new string('a', 63);
        var longest = string.Join('.', label, label, label, new string('b', 62));

        Assert.AreEqual(254, longest.Length);
        Assert.AreEqual(longest, Served("--throwaway-ech-key", longest, Url).ThrowawayEchKeyPublicName);
        Assert.AreEqual(SurlExitCode.FailedInit, Refused("--throwaway-ech-key", longest + "b", Url).ExitCode);
    }

    [TestMethod]
    public void Parse_EchKeyWithThrowawayEchKey_IsRefused()
    {
        var failure = Refused("--throwaway-ech-key", "public.test", "--ech-key", "ech.pem", Url);

        Assert.AreEqual(SurlExitCode.FailedInit, failure.ExitCode);
        Assert.AreEqual(EchKeyAndThrowaway, failure.Message);
        Assert.IsTrue(failure.FollowedByTryHelpLine);
    }

    [TestMethod]
    public void Parse_EchKeyWithThrowawayEchKeyAcrossAConfigFileAndTheLine_IsRefused() =>
        Assert.AreEqual(
            EchKeyAndThrowaway,
            CommandLineParser.Parse(
                ["-K", "surl.conf", "--throwaway-ech-key", "public.test", Url],
                [],
                new FakeConfigFileSource(("surl.conf", "ech-key = ech.pem\n"))).Failure!.Message);

    [TestMethod]
    [DataRow("--ech-key", "ech.pem", new[] { "--tlsauthtype", "SRP" }, "option --ech-key: cannot be used with TLS-SRP")]
    [DataRow("--throwaway-ech-key", "public.test", new string[0], "option --throwaway-ech-key: cannot be used with TLS-SRP")]
    public void Parse_EchBesideTlsSrp_IsRefused(string option, string argument, string[] type, string message) =>
        AssertRefused([option, argument, .. type, "--tlsuser", "u", "--tlspassword", "p", Url], message);

    [TestMethod]
    [DataRow("--ech-key", "ech.pem", "1.2")]
    [DataRow("--throwaway-ech-key", "public.test", "1.2")]
    [DataRow("--ech-key", "ech.pem", "1.1")]
    public void Parse_EchWithTlsMaxBelow13_IsRefused(string option, string argument, string highest)
    {
        var failure = Refused(option, argument, "--tlsv1.0", "--tls-max", highest, Url);

        Assert.AreEqual(SurlExitCode.FailedInit, failure.ExitCode);
        Assert.AreEqual($"option {option}: cannot be used with --tls-max below 1.3", failure.Message);
    }

    [TestMethod]
    public void Parse_EchWithTlsMax13_Serves() =>
        Assert.HasCount(1, Served("--ech-key", "ech.pem", "--tls-max", "1.3", "--tlsv1.3", Url).EchKeyFiles);

    [TestMethod]
    public void Parse_EchWithNoTlsListenUrl_Serves() =>
        Assert.HasCount(1, Served("--ech-key", "ech.pem", "http://127.0.0.1:0/").EchKeyFiles);

    private static SurlCommandLine Served(params string[] arguments)
    {
        var result = CommandLineParser.Parse(arguments);

        Assert.AreEqual(CommandLineOutcome.Serve, result.Outcome, result.Failure?.Message);
        return result.CommandLine!;
    }

    private static SurlCommandLine ServedWithConfig(string config)
    {
        var result = CommandLineParser.Parse(["-K", "surl.conf", Url], [], new FakeConfigFileSource(("surl.conf", config)));

        Assert.AreEqual(CommandLineOutcome.Serve, result.Outcome, result.Failure?.Message);
        return result.CommandLine!;
    }

    private static CommandLineFailure Refused(params string[] arguments)
    {
        var result = CommandLineParser.Parse(arguments);

        Assert.AreEqual(CommandLineOutcome.Refused, result.Outcome);
        return result.Failure!;
    }

    private static void AssertRefused(string[] arguments, string message) =>
        Assert.AreEqual(message, Refused(arguments).Message);
}
