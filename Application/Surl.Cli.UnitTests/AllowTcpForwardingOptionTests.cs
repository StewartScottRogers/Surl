using Surl.Protocol.Abstractions;

namespace Surl.Cli;

/// <summary>
/// <c>--allow-tcp-forwarding</c> and <c>--tcp-forwarding-destination</c> read into <see cref="SurlCommandLine"/>, and
/// their refusals (ADR-0051 Amendment 3 decisions 1 and 2, BL-2665).
/// </summary>
[TestClass]
public sealed class AllowTcpForwardingOptionTests
{
    private const string Url = "sftp://127.0.0.1:2222/";

    [TestMethod]
    public void Parse_NoForwardingOption_ForwardsNothing()
    {
        var commandLine = Served(Url);

        Assert.IsFalse(commandLine.AllowTcpForwarding);
        Assert.IsEmpty(commandLine.TcpForwardingDestinations);
    }

    [TestMethod]
    public void Parse_AllowTcpForwarding_IsTheBareSwitchForLoopback()
    {
        var commandLine = Served("--allow-tcp-forwarding", Url);

        Assert.IsTrue(commandLine.AllowTcpForwarding);
        Assert.IsEmpty(commandLine.TcpForwardingDestinations);
    }

    [TestMethod]
    public void Parse_NoAllowTcpForwarding_TurnsItOffAgain() =>
        Assert.IsFalse(Served("--allow-tcp-forwarding", "--no-allow-tcp-forwarding", Url).AllowTcpForwarding);

    [TestMethod]
    public void Parse_OneDestination_IsKeptAsWritten()
    {
        var commandLine = Served("--allow-tcp-forwarding", "--tcp-forwarding-destination", "db.test:5432", Url);

        CollectionAssert.AreEqual(new[] { "db.test:5432" }, commandLine.TcpForwardingDestinations.ToArray());
    }

    [TestMethod]
    public void Parse_RepeatedDestination_IsKeptInOrder()
    {
        var commandLine = Served(
            "--tcp-forwarding-destination=10.1.0.0/16:443", "--allow-tcp-forwarding", "--tcp-forwarding-destination", "[::1]:8000-8100", "--tcp-forwarding-destination", "*", Url);

        CollectionAssert.AreEqual(new[] { "10.1.0.0/16:443", "[::1]:8000-8100", "*" }, commandLine.TcpForwardingDestinations.ToArray());
    }

    [TestMethod]
    [DataRow("*")]
    [DataRow("127.0.0.1:8080")]
    [DataRow("db.test")]
    [DataRow("db.test:5432")]
    [DataRow("10.1.0.0/16:443")]
    [DataRow("::1")]
    [DataRow("[::1]:8000-8100")]
    [DataRow("192.0.2.1:*")]
    public void Parse_DestinationGrammar_AcceptsEachForm(string destination) =>
        Assert.AreEqual(destination, Served("--allow-tcp-forwarding", "--tcp-forwarding-destination", destination, Url).TcpForwardingDestinations[0]);

    [TestMethod]
    [DataRow("db.test:0")]
    [DataRow("db.test:65536")]
    [DataRow("db.test:9-1")]
    [DataRow("10.0.0.0/33")]
    [DataRow("-bad-")]
    [DataRow("bad host")]
    [DataRow("[::1")]
    public void Parse_MalformedDestination_IsRefusedWithExit2(string destination) =>
        AssertRefused(
            ["--allow-tcp-forwarding", "--tcp-forwarding-destination", destination, Url],
            "(2) --tcp-forwarding-destination: not a destination");

    [TestMethod]
    public void Parse_MalformedDestinationWithoutTheSwitch_IsRefusedAsNotADestinationFirst() =>
        AssertRefused(["--tcp-forwarding-destination", "bad host", Url], "(2) --tcp-forwarding-destination: not a destination");

    [TestMethod]
    public void Parse_DestinationWithoutTheSwitch_IsRefusedWithExit2() =>
        AssertRefused(["--tcp-forwarding-destination", "db.test:5432", Url], "(2) --tcp-forwarding-destination needs --allow-tcp-forwarding");

    [TestMethod]
    public void Parse_DestinationWithTheSwitchTurnedOff_IsRefusedWithExit2() =>
        AssertRefused(
            ["--allow-tcp-forwarding", "--tcp-forwarding-destination", "*", "--no-allow-tcp-forwarding", Url],
            "(2) --tcp-forwarding-destination needs --allow-tcp-forwarding");

    [TestMethod]
    public void Parse_DestinationWithoutAnArgument_RequiresParameter() =>
        AssertOptionRefused(["--tcp-forwarding-destination"], "option --tcp-forwarding-destination: requires parameter");

    [TestMethod]
    public void Parse_EmptyDestination_IsBlank() =>
        AssertOptionRefused(["--tcp-forwarding-destination", string.Empty, Url], $"option --tcp-forwarding-destination: {OptionArgumentReader.Blank}");

    [TestMethod]
    public void Parse_ForwardingOptionsFromAConfigFile_EqualTheSameOptionsOnTheCommandLine()
    {
        var fromFile = CommandLineParser.Parse(
            ["-K", "a.cfg", Url],
            [],
            new FakeConfigFileSource(("a.cfg", "allow-tcp-forwarding\ntcp-forwarding-destination = db.test:5432\n")));
        var fromCommandLine = Served("--allow-tcp-forwarding", "--tcp-forwarding-destination", "db.test:5432", Url);

        Assert.AreEqual(CommandLineOutcome.Serve, fromFile.Outcome, fromFile.Failure?.Message);
        Assert.IsTrue(fromFile.CommandLine!.AllowTcpForwarding);
        CollectionAssert.AreEqual(fromCommandLine.TcpForwardingDestinations.ToArray(), fromFile.CommandLine.TcpForwardingDestinations.ToArray());
    }

    [TestMethod]
    public void Destination_ReadsAnyNonEmptyTextAsGiven()
    {
        var refusal = TcpForwardingOptionReader.Destination.Read("db.test:5432", out var value);

        Assert.IsNull(refusal);
        Assert.AreEqual("db.test:5432", value);
    }

    [TestMethod]
    public void RefuseCombination_NoForwardingOption_RefusesNothing() =>
        Assert.IsNull(TcpForwardingOptionReader.RefuseCombination(new SurlCommandLine()));

    [TestMethod]
    public void RefuseCombination_TheSwitchAloneAndWithDestinations_RefusesNothing()
    {
        Assert.IsNull(TcpForwardingOptionReader.RefuseCombination(new SurlCommandLine { AllowTcpForwarding = true }));
        Assert.IsNull(TcpForwardingOptionReader.RefuseCombination(new SurlCommandLine { AllowTcpForwarding = true, TcpForwardingDestinations = ["*"] }));
    }

    private static void AssertRefused(string[] arguments, string message)
    {
        var result = CommandLineParser.Parse(arguments);

        Assert.AreEqual(CommandLineOutcome.Refused, result.Outcome);
        Assert.AreEqual(new CommandLineFailure(SurlExitCode.FailedInit, message), result.Failure);
    }

    private static void AssertOptionRefused(string[] arguments, string message)
    {
        var result = CommandLineParser.Parse(arguments);

        Assert.AreEqual(CommandLineOutcome.Refused, result.Outcome);
        Assert.AreEqual(new CommandLineFailure(SurlExitCode.FailedInit, message, FollowedByTryHelpLine: true), result.Failure);
    }

    private static SurlCommandLine Served(params string[] arguments)
    {
        var result = CommandLineParser.Parse(arguments);

        Assert.AreEqual(CommandLineOutcome.Serve, result.Outcome, result.Failure?.Message);
        Assert.IsNotNull(result.CommandLine);
        return result.CommandLine;
    }
}
