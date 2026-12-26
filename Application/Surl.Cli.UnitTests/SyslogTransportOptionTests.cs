using Surl.Protocol.Abstractions;

namespace Surl.Cli;

[TestClass]
public sealed class SyslogTransportOptionTests
{
    private static readonly string[] Schemes = ["syslog", "syslogs"];

    private static SurlCommandLine Served(params string[] arguments) =>
        CommandLineParser.Parse(arguments, Schemes).CommandLine!;

    [TestMethod]
    [DataRow("udp", new[] { "udp" })]
    [DataRow("tcp", new[] { "tcp" })]
    [DataRow("udp,tcp", new[] { "udp", "tcp" })]
    [DataRow("tcp,udp", new[] { "tcp", "udp" })]
    public void Parse_SyslogTransport_ReadsTheListInTheOrderGiven(string value, string[] transports) =>
        CollectionAssert.AreEqual(transports, Served("--syslog-transport", value, "syslog://127.0.0.1:5140").SyslogTransports.ToArray());

    [TestMethod]
    public void Parse_SyslogTransportInAnyCase_IsLowerCased() =>
        CollectionAssert.AreEqual(new[] { "tcp" }, Served("--syslog-transport=TCP", "syslog://127.0.0.1:5140").SyslogTransports.ToArray());

    [TestMethod]
    public void Parse_NoSyslogTransport_IsUdpThenTcp() =>
        CollectionAssert.AreEqual(new[] { "udp", "tcp" }, Served("syslog://127.0.0.1:5140").SyslogTransports.ToArray());

    [TestMethod]
    [DataRow("")]
    [DataRow("tcp,tcp")]
    [DataRow("udp,,tcp")]
    [DataRow("tls")]
    [DataRow("dtls")]
    public void Parse_BadSyslogTransport_IsRefusedAsDnsTransportIs(string value)
    {
        var result = CommandLineParser.Parse(["--syslog-transport", value, "syslog://127.0.0.1:5140"], Schemes);
        var dns = CommandLineParser.Parse(["--dns-transport", value == "tls" ? "bogus" : value, "dns://127.0.0.1:5300"], ["dns"]);

        Assert.AreEqual(SurlExitCode.FailedInit, result.Failure!.ExitCode);
        Assert.AreEqual(dns.Failure!.ExitCode, result.Failure.ExitCode);
        StringAssert.Contains(result.Failure.Message, "--syslog-transport");
    }

    [TestMethod]
    public void ReadSyslogTransports_Empty_IsBlankAndAWordNotListedIsBadlyUsed()
    {
        Assert.AreEqual(OptionArgumentReader.Blank, OptionArgumentReader.ReadSyslogTransports(string.Empty, out _));
        Assert.AreEqual(OptionArgumentReader.BadlyUsed, OptionArgumentReader.ReadSyslogTransports("tls", out _));
        Assert.AreEqual("comma-separated, in any case, no empty or repeated item: udp, tcp", OptionArgumentReader.SyslogTransports.Type.AllowedValues);
    }

    [TestMethod]
    [DataRow("syslog", 514, false)]
    [DataRow("syslogs", 6514, true)]
    public void Parse_SyslogListenUrlWithNoPort_TakesTheSchemesDefaultPort(string scheme, int port, bool isImplicitTls)
    {
        var listenUrl = Served($"{scheme}://127.0.0.1").ListenUrls.Single();

        Assert.AreEqual(port, listenUrl.Port);
        Assert.AreEqual(isImplicitTls, listenUrl.IsImplicitTls);
    }

    [TestMethod]
    [DataRow("syslog", "error;reply=x")]
    [DataRow("syslogs", "error;reply=x")]
    [DataRow("syslog", "refuse-login")]
    [DataRow("syslogs", "refuse-login")]
    public void Parse_AFaultKindSyslogNeverApplies_IsRefusedWithItsReason(string scheme, string fault)
    {
        var result = CommandLineParser.Parse(["--fault", $"{fault};scheme={scheme}", "syslog://127.0.0.1:5140"], Schemes);

        Assert.AreEqual(SurlExitCode.FailedInit, result.Failure!.ExitCode);
        StringAssert.Contains(result.Failure.Message, $"kind {fault.Split(';')[0]} does not apply to scheme {scheme}");
    }

    [TestMethod]
    [DataRow("delay;ms=5")]
    [DataRow("drop")]
    [DataRow("out-of-space")]
    public void Parse_AFaultKindSyslogApplies_IsRead(string fault) =>
        Assert.HasCount(1, Served("--fault", $"{fault};scheme=syslog", "syslog://127.0.0.1:5140").Faults);
}
