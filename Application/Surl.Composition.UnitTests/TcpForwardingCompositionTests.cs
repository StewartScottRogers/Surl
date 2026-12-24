using System.Net;
using Surl.Cli;
using Surl.Output;
using Surl.Protocol.Abstractions;
using Surl.Protocol.Ssh;

namespace Surl.Composition;

/// <summary>
/// <c>--allow-tcp-forwarding</c> and <c>--tcp-forwarding-destination</c> composed into the SSH server's forwarding and
/// its start warnings (ADR-0051 Amendment 3 decisions 3 and 5, BL-2665).
/// </summary>
[TestClass]
public sealed class TcpForwardingCompositionTests
{
    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public void Compose_WithoutTheSwitch_GivesNoForwardingAndMakesNoConnector()
    {
        var made = 0;

        var forwarding = TcpForwardingComposition.Compose(new SurlCommandLine(), _ => { made++; return new InMemoryOriginConnector(); });

        Assert.IsNull(forwarding);
        Assert.AreEqual(0, made);
    }

    [TestMethod]
    public void Compose_TheBareSwitch_AdmitsLoopbackAndNothingElse()
    {
        AllowedOriginRule? connectorRule = null;
        var connector = new InMemoryOriginConnector();

        var forwarding = TcpForwardingComposition.Compose(
            new SurlCommandLine { AllowTcpForwarding = true }, rule => { connectorRule = rule; return connector; });

        Assert.AreSame(connector, forwarding!.Connector);
        Assert.IsTrue(forwarding.Rule.Admits("127.0.0.1", 8080));
        Assert.IsFalse(forwarding.Rule.Admits("10.1.2.3", 8080));
        Assert.IsTrue(connectorRule!.Admits(new IPEndPoint(IPAddress.Loopback, 80)));
        Assert.IsFalse(connectorRule.Admits(new IPEndPoint(IPAddress.Parse("10.1.2.3"), 80)));
    }

    [TestMethod]
    public void Compose_ListedDestinations_WidenTheRuleAndTheConnectorsRangesButANameWidensNoRange()
    {
        AllowedOriginRule? connectorRule = null;

        var forwarding = TcpForwardingComposition.Compose(
            new SurlCommandLine { AllowTcpForwarding = true, TcpForwardingDestinations = ["10.1.0.0/16:443", "db.test:5432"] },
            rule => { connectorRule = rule; return new InMemoryOriginConnector(); });

        Assert.IsTrue(forwarding!.Rule.Admits("10.1.2.3", 443));
        Assert.IsFalse(forwarding.Rule.Admits("10.1.2.3", 80));
        Assert.IsTrue(forwarding.Rule.Admits("db.test", 5432));
        Assert.IsTrue(connectorRule!.Admits(new IPEndPoint(IPAddress.Parse("10.1.2.3"), 443)));
        Assert.IsFalse(connectorRule.Admits(new IPEndPoint(IPAddress.Parse("10.2.0.1"), 443)));
    }

    [TestMethod]
    public void Compose_AStar_AdmitsEveryHostAndEveryAddress()
    {
        AllowedOriginRule? connectorRule = null;

        var forwarding = TcpForwardingComposition.Compose(
            new SurlCommandLine { AllowTcpForwarding = true, TcpForwardingDestinations = ["*"] },
            rule => { connectorRule = rule; return new InMemoryOriginConnector(); });

        Assert.IsTrue(forwarding!.Rule.AdmitsEveryDestination);
        Assert.IsTrue(connectorRule!.Admits(new IPEndPoint(IPAddress.Parse("203.0.113.9"), 22)));
    }

    [TestMethod]
    public void Compose_ADestinationTheRuleDoesNotRead_IsLeftOut()
    {
        var forwarding = TcpForwardingComposition.Compose(
            new SurlCommandLine { AllowTcpForwarding = true, TcpForwardingDestinations = ["bad host"] }, _ => new InMemoryOriginConnector());

        Assert.IsEmpty(forwarding!.Rule.ListedAddressRanges);
        Assert.IsFalse(forwarding.Rule.Admits("bad host", 80));

        using var log = new StringWriter();
        TcpForwardingComposition.WriteLooseningWarnings(
            new SurlCommandLine { LogLevel = LogLevel.Info, AllowTcpForwarding = true, TcpForwardingDestinations = ["bad host"] }, log);
        StringAssert.EndsWith(log.ToString(), "may also open TCP connections to bad host" + Environment.NewLine);
    }

    [TestMethod]
    public void WriteLooseningWarnings_TheSwitchAndEachDestination_WritesOneLineEachFromInfoUp()
    {
        using var log = new StringWriter();
        var commandLine = new SurlCommandLine
        {
            LogLevel = LogLevel.Info,
            AllowTcpForwarding = true,
            TcpForwardingDestinations = ["db.test:5432", "*"],
        };

        TcpForwardingComposition.WriteLooseningWarnings(commandLine, log);

        Assert.AreEqual(
            "surl: warning: --allow-tcp-forwarding: a logged-in SSH client may open TCP connections to loopback" + Environment.NewLine
            + "surl: warning: --tcp-forwarding-destination db.test:5432: a logged-in SSH client may also open TCP connections to db.test:5432, but only at an address it resolves to that is loopback or listed too" + Environment.NewLine
            + "surl: warning: --tcp-forwarding-destination *: a logged-in SSH client may also open TCP connections to every host and port" + Environment.NewLine,
            log.ToString());
    }

    [TestMethod]
    public void WriteLooseningWarnings_AListedName_SaysItsAddressMustBeLoopbackOrListedToo()
    {
        using var log = new StringWriter();
        var commandLine = new SurlCommandLine
        {
            LogLevel = LogLevel.Info,
            AllowTcpForwarding = true,
            TcpForwardingDestinations = ["db.test", "10.1.0.5:5432", "10.2.0.0/16", "[::1]:80"],
        };

        TcpForwardingComposition.WriteLooseningWarnings(commandLine, log);

        const string Start = "surl: warning: --tcp-forwarding-destination ";
        const string May = ": a logged-in SSH client may also open TCP connections to ";
        CollectionAssert.AreEqual(
            new[]
            {
                Start + "db.test" + May + "db.test, but only at an address it resolves to that is loopback or listed too",
                Start + "10.1.0.5:5432" + May + "10.1.0.5:5432",
                Start + "10.2.0.0/16" + May + "10.2.0.0/16",
                Start + "[::1]:80" + May + "[::1]:80",
            },
            log.ToString().Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries).Skip(1).ToArray());
    }

    [TestMethod]
    public void WriteLooseningWarnings_QuietLevelOrNoSwitch_WritesNothing()
    {
        using var log = new StringWriter();

        TcpForwardingComposition.WriteLooseningWarnings(new SurlCommandLine { LogLevel = LogLevel.Error, AllowTcpForwarding = true }, log);
        TcpForwardingComposition.WriteLooseningWarnings(new SurlCommandLine { LogLevel = LogLevel.Info }, log);

        Assert.AreEqual(string.Empty, log.ToString());
    }

    [TestMethod]
    public async Task Start_TheSwitchWithADestination_GivesTheSshServerItsOwnConnectorRuleAndWarnsAtStart()
    {
        var rules = new List<AllowedOriginRule>();
        var seams = new StartTestSeams().Seams with
        {
            CreateOriginConnector = rule =>
            {
                rules.Add(rule);
                return new InMemoryOriginConnector();
            },
        };
        var commandLine = StartTestSeams.Parse(
            "--throwaway-hostkey", "--allow-tcp-forwarding", "--tcp-forwarding-destination", "10.1.0.0/16", "sftp://127.0.0.1:0");

        var start = await SurlServerComposition.ComposeAsync(commandLine, seams, TestContext.CancellationToken);
        await using var serving = start.Serving ?? throw new AssertFailedException(string.Join(' ', start.Failure!.Lines));

        Assert.HasCount(2, rules);
        Assert.IsFalse(rules[0].Admits(new IPEndPoint(IPAddress.Parse("10.1.2.3"), 80)));
        Assert.IsTrue(rules[1].Admits(new IPEndPoint(IPAddress.Parse("10.1.2.3"), 80)));
        Assert.IsTrue(rules[1].Admits(new IPEndPoint(IPAddress.Loopback, 80)));
    }
}
