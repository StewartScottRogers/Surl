using System.Net;
using Surl.Protocol.Abstractions;

namespace Surl.Cli;

/// <summary>The <c>--masque-address</c> and <c>--masque-client-address</c> options and their refusals (ADR-0216 decision 7, BL-2797).</summary>
[TestClass]
public sealed class MasqueOptionTests
{
    private static readonly ListenUrl MasqueUrl = new("masque", "127.0.0.1", 443);
    private static readonly ListenUrl HttpUrl = new("http", "127.0.0.1", 80);

    private static string? Refusal(string name, string argument)
    {
        Assert.IsTrue(CommandLineOptions.TryFindLong(name, out var option));
        var line = new SurlCommandLine();
        return option.ApplyArgument!(argument, ref line);
    }

    private static SurlCommandLine Apply(SurlCommandLine line, string name, string argument)
    {
        Assert.IsTrue(CommandLineOptions.TryFindLong(name, out var option));
        var failure = option.ApplyArgument!(argument, ref line);
        Assert.IsNull(failure, failure);
        return line;
    }

    private static CommandLineFailure? Combination(SurlCommandLine line, params ListenUrl[] urls) =>
        MasqueOptionReader.RefuseCombination(line, urls);

    [TestMethod]
    public void NoOption_HasTheDefaultsAndRefusesNothing()
    {
        var line = new SurlCommandLine();

        Assert.IsNull(line.MasqueAddress);
        Assert.IsNull(line.MasqueClientAddress);
        Assert.IsNull(Combination(line, HttpUrl));
    }

    [TestMethod]
    public void Options_ReadIPv4Addresses()
    {
        var line = Apply(new SurlCommandLine(), "masque-address", "10.99.0.1");
        line = Apply(line, "masque-client-address", "10.99.0.2");

        Assert.AreEqual(IPAddress.Parse("10.99.0.1"), line.MasqueAddress);
        Assert.AreEqual(IPAddress.Parse("10.99.0.2"), line.MasqueClientAddress);
        Assert.IsNull(Combination(line, MasqueUrl));
    }

    [TestMethod]
    [DataRow("masque-address")]
    [DataRow("masque-client-address")]
    public void Options_AreInTheMasqueAndSecurityCategories(string name)
    {
        Assert.IsTrue(CommandLineOptions.TryFindLong(name, out var option));

        CollectionAssert.AreEqual(new[] { "masque", "security" }, option.Help.Categories.ToArray());
    }

    [TestMethod]
    [DataRow("")]
    [DataRow("nonsense")]
    [DataRow("fd78::1")]
    public void Address_NotIPv4_IsRefused(string argument)
    {
        Assert.AreEqual(MasqueOptionReader.BadAddress, Refusal("masque-address", argument));
        Assert.AreEqual(MasqueOptionReader.BadAddress, Refusal("masque-client-address", argument));
    }

    [TestMethod]
    [DataRow("127.0.0.1")]
    [DataRow("0.0.0.0")]
    [DataRow("255.255.255.255")]
    [DataRow("224.0.0.1")]
    [DataRow("239.255.255.255")]
    [DataRow("169.254.1.1")]
    public void Address_Unusable_IsRefused(string argument)
    {
        Assert.AreEqual(MasqueOptionReader.UnusableAddress, Refusal("masque-address", argument));
        Assert.AreEqual(MasqueOptionReader.UnusableAddress, Refusal("masque-client-address", argument));
    }

    [TestMethod]
    [DataRow("10.0.0.1")]
    [DataRow("223.255.255.255")]
    [DataRow("240.0.0.1")]
    [DataRow("169.253.1.1")]
    public void Address_JustOutsideTheRefusedRanges_IsAccepted(string argument) =>
        Assert.IsNull(Refusal("masque-address", argument));

    [TestMethod]
    [DataRow("masque-address")]
    [DataRow("masque-client-address")]
    public void AnOption_WithoutAMasqueListenUrl_IsFailedInit(string name)
    {
        var line = Apply(new SurlCommandLine(), name, "10.99.0.1");

        Assert.AreEqual(new CommandLineFailure(SurlExitCode.FailedInit, MasqueOptionReader.NeedsAListenUrl), Combination(line, HttpUrl));
    }

    [TestMethod]
    public void EqualAddresses_AreFailedInit()
    {
        var line = Apply(Apply(new SurlCommandLine(), "masque-address", "10.99.0.1"), "masque-client-address", "10.99.0.1");

        Assert.AreEqual(new CommandLineFailure(SurlExitCode.FailedInit, MasqueOptionReader.AddressesAreEqual), Combination(line, MasqueUrl));
    }

    [TestMethod]
    public void AnAddressEqualToTheOthersDefault_IsFailedInit()
    {
        var proxyIsClientDefault = Apply(new SurlCommandLine(), "masque-address", "10.78.0.2");
        var clientIsProxyDefault = Apply(new SurlCommandLine(), "masque-client-address", "10.78.0.1");

        Assert.AreEqual(MasqueOptionReader.AddressesAreEqual, Combination(proxyIsClientDefault, MasqueUrl)!.Message);
        Assert.AreEqual(MasqueOptionReader.AddressesAreEqual, Combination(clientIsProxyDefault, MasqueUrl)!.Message);
    }

    [TestMethod]
    public void Parse_TheOptionsWithAMasqueListenUrl_Serves()
    {
        var result = CommandLineParser.Parse(
            ["--masque-address", "10.99.0.1", "--masque-client-address", "10.99.0.2", "masque://127.0.0.1:0/"], ["masque"]);

        Assert.AreEqual(CommandLineOutcome.Serve, result.Outcome);
        Assert.AreEqual(IPAddress.Parse("10.99.0.1"), result.CommandLine!.MasqueAddress);
        Assert.AreEqual(IPAddress.Parse("10.99.0.2"), result.CommandLine.MasqueClientAddress);
    }

    [TestMethod]
    public void Parse_TheOptionWithoutAMasqueListenUrl_IsExit2()
    {
        var result = CommandLineParser.Parse(["--masque-address", "10.99.0.1", "http://127.0.0.1:0/"], ["masque"]);

        Assert.AreEqual(CommandLineOutcome.Refused, result.Outcome);
        Assert.AreEqual(SurlExitCode.FailedInit, result.Failure!.ExitCode);
    }
}
