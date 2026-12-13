using Surl.Protocol.Abstractions;

namespace Surl.Cli;

/// <summary><c>--ws-subprotocol</c> and <c>--ws-subprotocol-required</c> read into <see cref="SurlCommandLine"/> and their refusals (ADR-0225 decision 3, BL-2768).</summary>
[TestClass]
public sealed class WsSubprotocolOptionTests
{
    private const string ListenUrl = "ws://127.0.0.1:0/";

    private static CommandLineParseResult Parse(params string[] options) => CommandLineParser.Parse(options, []);

    private static void AssertRefused(CommandLineParseResult result, string text)
    {
        Assert.IsNotNull(result.Failure, "the line was served");
        Assert.AreEqual(SurlExitCode.FailedInit, result.Failure.ExitCode);
        Assert.AreEqual(text, result.Failure.Message);
        Assert.IsTrue(result.Failure.FollowedByTryHelpLine);
    }

    [TestMethod]
    public void NoOption_ServesNoSubprotocol()
    {
        var line = Parse(ListenUrl).CommandLine!;

        Assert.IsEmpty(line.WsSubprotocols);
        Assert.IsFalse(line.WsSubprotocolRequired);
    }

    [TestMethod]
    [DataRow("graphql-transport-ws")]
    [DataRow("wamp.2.json")]
    [DataRow("v12.stomp")]
    public void EachName_IsRead(string name)
    {
        CollectionAssert.AreEqual(new[] { name }, Parse("--ws-subprotocol", name, ListenUrl).CommandLine!.WsSubprotocols.ToArray());
    }

    [TestMethod]
    public void Repeats_KeepOrderAndDropARepeatedName()
    {
        var line = Parse("--ws-subprotocol", "v12.stomp", "--ws-subprotocol", "wamp.2.json", "--ws-subprotocol", "v12.stomp", ListenUrl).CommandLine!;

        CollectionAssert.AreEqual(new[] { "v12.stomp", "wamp.2.json" }, line.WsSubprotocols.ToArray());
    }

    [TestMethod]
    [DataRow("chat")]
    [DataRow("V12.STOMP")]
    [DataRow("")]
    public void UnknownName_IsRefusedNamingTheThreeAndNotEchoingTheName(string name)
    {
        AssertRefused(
            Parse("--ws-subprotocol", name, ListenUrl),
            "option --ws-subprotocol: the name must be graphql-transport-ws, wamp.2.json or v12.stomp");
    }

    [TestMethod]
    public void WithWss_IsAccepted()
    {
        Assert.IsNull(Parse("--ws-subprotocol", "v12.stomp", "wss://127.0.0.1:0/").Failure);
    }

    [TestMethod]
    public void WithoutAWebSocketListenUrl_IsRefused()
    {
        AssertRefused(
            Parse("--ws-subprotocol", "v12.stomp", "http://127.0.0.1:0/"),
            "option ws-subprotocol: needs a ws or wss listen URL");
    }

    [TestMethod]
    public void Required_WithASubprotocol_IsOn()
    {
        Assert.IsTrue(Parse("--ws-subprotocol", "v12.stomp", "--ws-subprotocol-required", ListenUrl).CommandLine!.WsSubprotocolRequired);
    }

    [TestMethod]
    public void Required_WithoutASubprotocol_IsRefused()
    {
        AssertRefused(Parse("--ws-subprotocol-required", ListenUrl), "option ws-subprotocol-required: needs --ws-subprotocol");
    }

    [TestMethod]
    public void Required_Negated_NeedsNothing()
    {
        Assert.IsFalse(Parse("--ws-subprotocol-required", "--no-ws-subprotocol-required", ListenUrl).CommandLine!.WsSubprotocolRequired);
    }

    [TestMethod]
    public void BesideWsEcho_IsAccepted()
    {
        var line = Parse("--ws-echo", "--ws-subprotocol", "v12.stomp", ListenUrl).CommandLine!;

        Assert.IsTrue(line.WsEcho);
        CollectionAssert.AreEqual(new[] { "v12.stomp" }, line.WsSubprotocols.ToArray());
    }

    [TestMethod]
    public void InAConfigFile_IsReadAsTheOptionNames()
    {
        var source = new FakeConfigFileSource(("cfg", "ws-subprotocol = wamp.2.json\nws-subprotocol-required\n"));

        var line = CommandLineParser.Parse(["-K", "cfg", ListenUrl], [], source).CommandLine!;

        CollectionAssert.AreEqual(new[] { "wamp.2.json" }, line.WsSubprotocols.ToArray());
        Assert.IsTrue(line.WsSubprotocolRequired);
    }
}
