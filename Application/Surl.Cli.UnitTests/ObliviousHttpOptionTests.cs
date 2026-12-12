using Surl.Protocol.Abstractions;

namespace Surl.Cli;

/// <summary>The <c>--ohttp-*</c> options read into <see cref="SurlCommandLine"/> and their refusals (ADR-0215 decisions 3, 4, 7 and 8 and amendment 2, BL-2681).</summary>
[TestClass]
public sealed class ObliviousHttpOptionTests
{
    private const string ListenUrl = "http://127.0.0.1:0/";

    private static CommandLineParseResult Parse(params string[] options) => CommandLineParser.Parse([.. options, ListenUrl], []);

    private static void AssertRefused(CommandLineParseResult result, string text)
    {
        Assert.IsNotNull(result.Failure, "the line was served");
        Assert.AreEqual(SurlExitCode.FailedInit, result.Failure.ExitCode);
        Assert.AreEqual(text, result.Failure.Message);
    }

    [TestMethod]
    public void NoOption_HasTheDefaults()
    {
        var line = Parse().CommandLine!;

        Assert.IsNull(line.OhttpGatewayPath);
        Assert.IsEmpty(line.OhttpRelays);
        Assert.IsNull(line.OhttpKeyFile);
        Assert.IsNull(line.OhttpSeed);
        Assert.IsFalse(line.OhttpRelayInsecure);
    }

    [TestMethod]
    public void GatewayKeyAndSeed_AreKeptAsGiven()
    {
        var line = Parse("--ohttp-gateway", "/gateway", "--ohttp-key", "gw.key", "--ohttp-seed", "42").CommandLine!;

        Assert.AreEqual("/gateway", line.OhttpGatewayPath);
        Assert.AreEqual("gw.key", line.OhttpKeyFile);
        Assert.AreEqual(42L, line.OhttpSeed);
    }

    [TestMethod]
    public void RelayToAPlainGateway_IsReadIntoItsParts()
    {
        var relay = Parse("--ohttp-relay", "/relay=http://127.0.0.1:8081/gateway").CommandLine!.OhttpRelays.Single();

        Assert.AreEqual(new ObliviousRelayDefinition("/relay", false, "127.0.0.1", 8081, "/gateway"), relay);
    }

    /// <summary>BL-2785's first box: an https gateway URL is accepted, with the scheme's own port when none is given.</summary>
    [TestMethod]
    public void RelayToAnHttpsGateway_IsAcceptedWithPort443ByDefault()
    {
        var result = Parse("--ohttp-relay", "/relay=https://gateway.example/gateway");

        Assert.IsNull(result.Failure);
        Assert.AreEqual(new ObliviousRelayDefinition("/relay", true, "gateway.example", 443, "/gateway"), result.CommandLine!.OhttpRelays.Single());
    }

    [TestMethod]
    public void RelayUrl_WithNoPathNoPortAnIpv6HostAndAnyCaseScheme_IsReadWithTheDefaults()
    {
        var relays = Parse("--ohttp-relay", "/a=HTTP://gateway.example", "--ohttp-relay", "/b=Https://[::1]:9443/g/h").CommandLine!.OhttpRelays;

        Assert.AreEqual(new ObliviousRelayDefinition("/a", false, "gateway.example", 80, "/"), relays[0]);
        Assert.AreEqual(new ObliviousRelayDefinition("/b", true, "::1", 9443, "/g/h"), relays[1]);
    }

    [TestMethod]
    public void RelayInsecure_IsAcceptedWithAnHttpsRelayAndCanBeTurnedOff()
    {
        Assert.IsTrue(Parse("--ohttp-relay", "/r=https://h/g", "--ohttp-relay-insecure").CommandLine!.OhttpRelayInsecure);
        Assert.IsFalse(Parse("--ohttp-relay", "/r=https://h/g", "--ohttp-relay-insecure", "--no-ohttp-relay-insecure").CommandLine!.OhttpRelayInsecure);
    }

    [TestMethod]
    public void SixteenRelays_AreAccepted()
    {
        var options = Enumerable.Range(0, 16).SelectMany(index => new[] { "--ohttp-relay", $"/r{index}=http://h/g" }).ToArray();

        Assert.HasCount(16, Parse(options).CommandLine!.OhttpRelays);
    }

    [TestMethod]
    public void ASeventeenthRelay_IsRefused()
    {
        var options = Enumerable.Range(0, 17).SelectMany(index => new[] { "--ohttp-relay", $"/r{index}=http://h/g" }).ToArray();

        AssertRefused(Parse(options), "option --ohttp-relay: no more than 16 relays");
    }

    [TestMethod]
    public void RelayPathGivenTwice_IsRefused() =>
        AssertRefused(
            Parse("--ohttp-relay", "/r=http://h/g", "--ohttp-relay", "/r=http://other/g"),
            "option --ohttp-relay: the relay path is already another --ohttp-relay's");

    [TestMethod]
    [DataRow("gateway")]
    [DataRow("/a/../b")]
    [DataRow("/a?b")]
    [DataRow("/a#b")]
    [DataRow("/a b")]
    [DataRow("/a\\b")]
    public void GatewayPathThatIsNotAPlainAbsolutePath_IsRefused(string path) =>
        AssertRefused(Parse("--ohttp-gateway", path), "option --ohttp-gateway: " + ObliviousHttpOptionReader.BadPath);

    [TestMethod]
    public void GatewayPathPastTwoHundredFiftySixCharacters_IsRefused() =>
        AssertRefused(Parse("--ohttp-gateway", "/" + new string('a', 256)), "option --ohttp-gateway: " + ObliviousHttpOptionReader.BadPath);

    [TestMethod]
    public void RelayWithoutAnEqualsSign_IsRefused() =>
        AssertRefused(Parse("--ohttp-relay", "/relay"), "option --ohttp-relay: " + ObliviousHttpOptionReader.NotPathEqualsUrl);

    [TestMethod]
    public void RelayWithABadRelayPath_IsRefused() =>
        AssertRefused(Parse("--ohttp-relay", "relay=http://h/g"), "option --ohttp-relay: " + ObliviousHttpOptionReader.BadPath);

    [TestMethod]
    [DataRow("ftp://h/g")]
    [DataRow("h/g")]
    [DataRow("http:///g")]
    [DataRow("http://user:pass@h/g")]
    [DataRow("http://h:0/g")]
    [DataRow("http://h:99999/g")]
    [DataRow("http://h:abc/g")]
    [DataRow("http://h/g?x=1")]
    [DataRow("http://h/g#top")]
    [DataRow("http://h?x=1")]
    [DataRow("http://h/a/../g")]
    public void RelayWithABadGatewayUrl_IsRefusedWithoutEchoingIt(string url) =>
        AssertRefused(Parse("--ohttp-relay", "/r=" + url), "option --ohttp-relay: " + ObliviousHttpOptionReader.BadGatewayUrl);

    [TestMethod]
    public void RelayAtTheGatewayPath_IsRefused() =>
        AssertRefused(
            Parse("--ohttp-gateway", "/gateway", "--ohttp-relay", "/gateway=http://h/g"),
            "(2) --ohttp-relay: a relay path cannot be the --ohttp-gateway path or its well-known path");

    [TestMethod]
    public void RelayAtTheWellKnownGatewayPath_IsRefusedWhenThereIsAGateway() =>
        AssertRefused(
            Parse("--ohttp-gateway", "/gateway", "--ohttp-relay", "/.well-known/ohttp-gateway=http://h/g"),
            "(2) --ohttp-relay: a relay path cannot be the --ohttp-gateway path or its well-known path");

    [TestMethod]
    public void RelayAtAPathNoGatewayClaims_IsAccepted() =>
        Assert.IsNull(Parse("--ohttp-relay", "/gateway=http://h/g").Failure);

    [TestMethod]
    public void KeyWithoutTheGateway_IsRefusedWithoutTheFileName() =>
        AssertRefused(Parse("--ohttp-key", "secret-name.key"), "(2) --ohttp-key: needs --ohttp-gateway");

    [TestMethod]
    public void SeedWithoutTheGateway_IsRefused() =>
        AssertRefused(Parse("--ohttp-seed", "5"), "(2) --ohttp-seed: needs --ohttp-gateway");

    [TestMethod]
    public void RelayInsecureWithoutAnHttpsRelay_IsRefused()
    {
        const string text = "(2) --ohttp-relay-insecure: needs an --ohttp-relay whose gateway URL is https";

        AssertRefused(Parse("--ohttp-relay-insecure"), text);
        AssertRefused(Parse("--ohttp-relay", "/r=http://h/g", "--ohttp-relay-insecure"), text);
    }

    [TestMethod]
    [DataRow("--ohttp-gateway", "/a", "/b")]
    [DataRow("--ohttp-key", "a.key", "b.key")]
    [DataRow("--ohttp-seed", "1", "2")]
    public void AnOptionThatMayBeGivenOnce_GivenTwice_IsRefusedWithoutEchoingAValue(string option, string first, string second) =>
        AssertRefused(Parse(option, first, option, second), $"option {option}: was given twice");

    [TestMethod]
    [DataRow("--ohttp-seed", "-1")]
    [DataRow("--ohttp-seed", "x")]
    public void ASeedThatIsNotAnInteger_IsRefused(string option, string value) =>
        Assert.IsNotNull(Parse(option, value).Failure);

    [TestMethod]
    public void IsGivenOnce_NamesExactlyTheThreeSingleValueOptions()
    {
        Assert.IsTrue(ObliviousHttpOptionReader.IsGivenOnce("ohttp-gateway"));
        Assert.IsTrue(ObliviousHttpOptionReader.IsGivenOnce("ohttp-key"));
        Assert.IsTrue(ObliviousHttpOptionReader.IsGivenOnce("ohttp-seed"));
        Assert.IsFalse(ObliviousHttpOptionReader.IsGivenOnce("ohttp-relay"));
    }

    [TestMethod]
    public void RefuseLatest_NullRelays_Throws() =>
        Assert.Throws<ArgumentNullException>(() => ObliviousHttpOptionReader.RefuseLatest(null!));
}
