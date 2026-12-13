using Surl.Protocol.Abstractions;

namespace Surl.Cli;

/// <summary><c>--ws-extended-connect</c> read into <see cref="SurlCommandLine"/> and its refusals (ADR-0227 decision 3, BL-2881).</summary>
[TestClass]
public sealed class WebSocketExtendedConnectOptionTests
{
    private const string WsUrl = "ws://127.0.0.1:0/";

    private static CommandLineParseResult Parse(params string[] options) => CommandLineParser.Parse(options, []);

    private static void AssertRefused(CommandLineParseResult result, string text)
    {
        Assert.IsNotNull(result.Failure, "the line was served");
        Assert.AreEqual(SurlExitCode.FailedInit, result.Failure.ExitCode);
        Assert.AreEqual(text, result.Failure.Message);
        Assert.IsTrue(result.Failure.FollowedByTryHelpLine);
    }

    [TestMethod]
    public void NoOption_ChangesNothing()
    {
        Assert.IsEmpty(Parse(WsUrl).CommandLine!.WsExtendedConnect);
    }

    [TestMethod]
    [DataRow("h2")]
    public void H2_IsReadWithAWsListenUrl(string version)
    {
        CollectionAssert.AreEqual(new[] { version }, Parse("--ws-extended-connect", version, WsUrl).CommandLine!.WsExtendedConnect.ToArray());
    }

    [TestMethod]
    public void H2_IsReadWithAWssListenUrl()
    {
        Assert.IsNull(Parse("--ws-extended-connect", "h2", "wss://127.0.0.1:0/").Failure);
    }

    [TestMethod]
    public void H3_WithAnHttpsListenUrlAndHttp3_IsRead()
    {
        var line = Parse("--ws-extended-connect", "h3", "--http3", WsUrl, "https://127.0.0.1:0/").CommandLine!;

        CollectionAssert.AreEqual(new[] { "h3" }, line.WsExtendedConnect.ToArray());
    }

    [TestMethod]
    public void Repeats_KeepOrderAndDropARepeatedValue()
    {
        var line = Parse("--ws-extended-connect", "h2", "--ws-extended-connect", "h3", "--ws-extended-connect", "h2", "--http3", WsUrl, "https://127.0.0.1:0/").CommandLine!;

        CollectionAssert.AreEqual(new[] { "h2", "h3" }, line.WsExtendedConnect.ToArray());
    }

    [TestMethod]
    [DataRow("h1")]
    [DataRow("H2")]
    [DataRow("")]
    public void UnknownVersion_IsRefusedNamingBothAndNotEchoingIt(string version)
    {
        AssertRefused(Parse("--ws-extended-connect", version, WsUrl), "option --ws-extended-connect: the version must be h2 or h3");
    }

    [TestMethod]
    public void WithoutAWebSocketListenUrl_IsRefused()
    {
        AssertRefused(
            Parse("--ws-extended-connect", "h2", "http://127.0.0.1:0/"),
            "option ws-extended-connect: needs a ws or wss listen URL");
    }

    [TestMethod]
    public void H3_WithoutAnHttpsListenUrl_IsRefused()
    {
        AssertRefused(
            Parse("--ws-extended-connect", "h3", "--http3", WsUrl),
            "option ws-extended-connect: h3 needs an https listen URL");
    }

    [TestMethod]
    public void H3_WithoutHttp3_IsRefused()
    {
        AssertRefused(
            Parse("--ws-extended-connect", "h3", WsUrl, "https://127.0.0.1:0/"),
            "option ws-extended-connect: h3 needs --http3");
    }

    [TestMethod]
    public void InAConfigFile_IsReadAsTheOptionName()
    {
        var source = new FakeConfigFileSource(("cfg", "ws-extended-connect = h2\n"));

        var line = CommandLineParser.Parse(["-K", "cfg", WsUrl], [], source).CommandLine!;

        CollectionAssert.AreEqual(new[] { "h2" }, line.WsExtendedConnect.ToArray());
    }
}
