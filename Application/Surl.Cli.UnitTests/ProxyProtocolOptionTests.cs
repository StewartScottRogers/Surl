namespace Surl.Cli;

/// <summary>
/// <c>--haproxy-protocol</c> read into <see cref="SurlCommandLine.HaproxyProtocol"/>, on the command line and in a
/// <c>-K</c> file (ADR-0239 decision 1, BL-3122).
/// </summary>
[TestClass]
public sealed class ProxyProtocolOptionTests
{
    private const string Url = "http://127.0.0.1:8080/";

    [TestMethod]
    public void Parse_NoProxyProtocolOption_IsOff() =>
        Assert.IsFalse(Served(Url).HaproxyProtocol);

    [TestMethod]
    public void Parse_HaproxyProtocol_IsOn() =>
        Assert.IsTrue(Served("--haproxy-protocol", Url).HaproxyProtocol);

    [TestMethod]
    public void Parse_NoHaproxyProtocol_TurnsItOffAgain() =>
        Assert.IsFalse(Served("--haproxy-protocol", "--no-haproxy-protocol", Url).HaproxyProtocol);

    [TestMethod]
    public void Parse_HaproxyProtocolInAConfigFile_IsOn()
    {
        var result = CommandLineParser.Parse(["-K", "surl.conf", Url], [], new FakeConfigFileSource(("surl.conf", "haproxy-protocol\n")));

        Assert.AreEqual(CommandLineOutcome.Serve, result.Outcome, result.Failure?.Message);
        Assert.IsTrue(result.CommandLine!.HaproxyProtocol);
    }

    private static SurlCommandLine Served(params string[] arguments)
    {
        var result = CommandLineParser.Parse(arguments);

        Assert.AreEqual(CommandLineOutcome.Serve, result.Outcome, result.Failure?.Message);
        return result.CommandLine!;
    }
}
