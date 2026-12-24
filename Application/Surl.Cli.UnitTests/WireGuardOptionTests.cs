using System.Net;
using Surl.Protocol.Abstractions;

namespace Surl.Cli;

/// <summary>The <c>--wireguard-*</c> options read into <see cref="SurlCommandLine"/> and their refusals (ADR-0219 decision 3, BL-2712).</summary>
[TestClass]
public sealed class WireGuardOptionTests
{
    private const string Url = "http://127.0.0.1:8080/";
    private static readonly ListenUrl PeerUrl = new("wireguard", "127.0.0.1", 51820);
    private static readonly string KeyA = KeyOf(1);
    private static readonly string KeyB = KeyOf(2);

    private static string KeyOf(byte first) => Convert.ToBase64String(Enumerable.Range(first, 32).Select(n => (byte)n).ToArray());

    private static SurlCommandLine Apply(SurlCommandLine line, string name, string argument)
    {
        Assert.IsTrue(CommandLineOptions.TryFindLong(name, out var option));
        var failure = option.ApplyArgument!(argument, ref line);
        Assert.IsNull(failure, failure);
        return line;
    }

    private static string? Refusal(string name, string argument)
    {
        Assert.IsTrue(CommandLineOptions.TryFindLong(name, out var option));
        var line = new SurlCommandLine();
        return option.ApplyArgument!(argument, ref line);
    }

    private static string? Combination(SurlCommandLine line, params ListenUrl[] urls) =>
        WireGuardOptionReader.RefuseCombination(line, urls)?.Message;

    [TestMethod]
    public void NoOption_HasTheDefaults()
    {
        var line = new SurlCommandLine();

        Assert.IsNull(line.WireGuardPrivateKeyFile);
        Assert.IsEmpty(line.WireGuardPeers);
        Assert.IsEmpty(line.WireGuardPresharedKeys);
        Assert.IsNull(line.WireGuardAddress);
        Assert.IsNull(line.WireGuardMtu);
        Assert.IsFalse(line.WireGuardAcceptAnyPeer);
        Assert.IsNull(line.WireGuardSeed);
        Assert.IsNull(Combination(line, new ListenUrl("http", "127.0.0.1", 80)));
    }

    [TestMethod]
    public void PrivateKey_IsAPathKeptAsGiven() =>
        Assert.AreEqual("wg.key", Apply(new SurlCommandLine(), "wireguard-private-key", "wg.key").WireGuardPrivateKeyFile);

    [TestMethod]
    public void Peer_ReadsAKeyAloneAndWithIPv4AndIPv6Addresses()
    {
        var line = Apply(new SurlCommandLine(), "wireguard-peer", KeyA);
        line = Apply(line, "wireguard-peer", KeyB + ",10.77.0.2");
        line = Apply(line, "wireguard-peer", KeyOf(3) + ",fd00::2");

        CollectionAssert.AreEqual(
            new[] { new ConfiguredWireGuardPeer(KeyA, null), new(KeyB, IPAddress.Parse("10.77.0.2")), new(KeyOf(3), IPAddress.Parse("fd00::2")) },
            line.WireGuardPeers.ToArray());
    }

    [TestMethod]
    [DataRow("")]
    [DataRow("short")]
    [DataRow("AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA")]
    [DataRow("!AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA=")]
    [DataRow("AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA==")]
    public void Peer_KeyThatIsNot32BytesOfBase64_IsRefusedWithoutEchoingIt(string key)
    {
        Assert.AreEqual(WireGuardOptionReader.BadPublicKey, Refusal("wireguard-peer", key));
        Assert.AreEqual(WireGuardOptionReader.BadPublicKey, Refusal("wireguard-peer", key + ",10.0.0.2"));
    }

    [TestMethod]
    [DataRow("")]
    [DataRow("not-an-address")]
    public void Peer_BadClientAddress_IsRefused(string address) =>
        Assert.AreEqual(WireGuardOptionReader.BadClientAddress, Refusal("wireguard-peer", KeyA + "," + address));

    [TestMethod]
    public void PresharedKey_ReadsTheKeyBeforeItsPaddingAndTheFileAfterIt()
    {
        var line = Apply(new SurlCommandLine(), "wireguard-preshared-key", KeyA + "=dir/psk=1.key");

        Assert.AreEqual(new ConfiguredWireGuardPresharedKey(KeyA, "dir/psk=1.key"), line.WireGuardPresharedKeys.Single());
    }

    [TestMethod]
    [DataRow("")]
    [DataRow("noequals")]
    [DataRow("AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA=")]
    [DataRow("AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA==")]
    public void PresharedKey_WithoutKeyEqualsFile_IsRefused(string argument) =>
        Assert.AreEqual(WireGuardOptionReader.NeedsKeyAndFile, Refusal("wireguard-preshared-key", argument));

    [TestMethod]
    public void PresharedKey_WithABadKey_IsRefused() =>
        Assert.AreEqual(WireGuardOptionReader.BadPublicKey, Refusal("wireguard-preshared-key", "AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA==" + "=f"));

    [TestMethod]
    public void Address_ReadsIPv4AndIPv6()
    {
        Assert.AreEqual(IPAddress.Parse("10.1.0.1"), Apply(new SurlCommandLine(), "wireguard-address", "10.1.0.1").WireGuardAddress);
        Assert.AreEqual(IPAddress.Parse("fd00::1"), Apply(new SurlCommandLine(), "wireguard-address", "fd00::1").WireGuardAddress);
    }

    [TestMethod]
    public void Address_ThatIsNotAnAddress_IsRefused() =>
        Assert.AreEqual(WireGuardOptionReader.BadTunnelAddress, Refusal("wireguard-address", "host.test"));

    [TestMethod]
    [DataRow("127.0.0.1")]
    [DataRow("::1")]
    [DataRow("0.0.0.0")]
    [DataRow("::")]
    [DataRow("255.255.255.255")]
    [DataRow("224.0.0.1")]
    [DataRow("ff02::1")]
    [DataRow("169.254.1.1")]
    [DataRow("fe80::1")]
    public void Address_Unusable_IsRefused(string address) =>
        Assert.AreEqual(WireGuardOptionReader.UnusableTunnelAddress, Refusal("wireguard-address", address));

    [TestMethod]
    [DataRow("576", 576)]
    [DataRow("1420", 1420)]
    [DataRow("1500", 1500)]
    public void Mtu_InRange_IsRead(string text, int expected) =>
        Assert.AreEqual(expected, Apply(new SurlCommandLine(), "wireguard-mtu", text).WireGuardMtu);

    [TestMethod]
    [DataRow("575")]
    [DataRow("1501")]
    [DataRow("-1420")]
    [DataRow("abc")]
    [DataRow("")]
    public void Mtu_OutOfRange_IsRefused(string text) =>
        Assert.AreEqual(WireGuardOptionReader.BadMtu, Refusal("wireguard-mtu", text));

    [TestMethod]
    public void Seed_IsReadAsRandomSeedIs()
    {
        Assert.AreEqual(42L, Apply(new SurlCommandLine(), "wireguard-seed", "42").WireGuardSeed);
        Assert.IsNotNull(Refusal("wireguard-seed", "-1"));
    }

    [TestMethod]
    public void AcceptAnyPeer_IsANegatableSwitch()
    {
        Assert.IsTrue(CommandLineOptions.TryFindLong("wireguard-accept-any-peer", out var option));
        var on = option.SetFlag!(new SurlCommandLine(), true);

        Assert.IsTrue(on.WireGuardAcceptAnyPeer);
        Assert.IsFalse(option.SetFlag!(on, false).WireGuardAcceptAnyPeer);
    }

    [TestMethod]
    public void KeyRows_HoldSecrets_AndLooseningRowsExplainThemselves()
    {
        foreach (var name in new[] { "wireguard-private-key", "wireguard-preshared-key" })
        {
            Assert.IsTrue(CommandLineOptions.TryFindLong(name, out var option));
            Assert.IsTrue(option.ArgumentHoldsSecret, name);
        }

        foreach (var name in new[] { "wireguard-accept-any-peer", "wireguard-seed" })
        {
            Assert.IsTrue(CommandLineOptions.TryFindLong(name, out var option));
            Assert.IsFalse(string.IsNullOrWhiteSpace(option.Help.Explanation), name);
        }
    }

    [TestMethod]
    public void Parse_AnOptionWithoutAWireGuardListenUrl_IsRefusedWithExit2()
    {
        var result = CommandLineParser.Parse(["--wireguard-mtu", "1400", Url]);

        Assert.AreEqual(CommandLineOutcome.Refused, result.Outcome);
        Assert.AreEqual(new CommandLineFailure(SurlExitCode.FailedInit, WireGuardOptionReader.NeedsAListenUrl), result.Failure);
    }

    [TestMethod]
    public void Parse_AWireGuardListenUrlWithNoOption_IsRefusedForWantOfAPeer()
    {
        var result = CommandLineParser.Parse(["wireguard://127.0.0.1:0/"], ["wireguard"]);

        Assert.AreEqual(CommandLineOutcome.Refused, result.Outcome);
        Assert.AreEqual(new CommandLineFailure(SurlExitCode.FailedInit, WireGuardOptionReader.NeedsAPeer), result.Failure);
    }

    [TestMethod]
    public void Parse_AWireGuardListenUrlWithAPeerOrAcceptAnyPeer_IsAccepted()
    {
        Assert.IsNotNull(CommandLineParser.Parse(["--wireguard-peer", KeyA, "wireguard://127.0.0.1:0/"], ["wireguard"]).CommandLine);
        Assert.IsNotNull(CommandLineParser.Parse(["--wireguard-accept-any-peer", "wireguard://127.0.0.1:0/"], ["wireguard"]).CommandLine);
    }

    [TestMethod]
    public void Parse_AWireGuardListenUrlWithTheExtensionsOff_IsAnUnsupportedProtocol() =>
        Assert.AreEqual(SurlExitCode.UnsupportedProtocol, CommandLineParser.Parse(["wireguard://127.0.0.1:0/"]).Failure?.ExitCode);

    [TestMethod]
    public void Combination_NoOptionAndNoWireGuardUrl_IsAccepted() =>
        Assert.IsNull(Combination(new SurlCommandLine(), new ListenUrl("http", "127.0.0.1", 80)));

    [TestMethod]
    public void Parse_BadKey_IsRefusedNamingTheOptionNotTheKey()
    {
        var result = CommandLineParser.Parse(["--wireguard-peer", "secret-looking-text", Url]);

        Assert.AreEqual($"option --wireguard-peer: {WireGuardOptionReader.BadPublicKey}", result.Failure?.Message);
        Assert.AreEqual(SurlExitCode.FailedInit, result.Failure?.ExitCode);
        Assert.DoesNotContain("secret-looking-text", result.Failure!.Message);
    }

    [TestMethod]
    public void Parse_PrivateKeyPathIsNotEchoedByItsOwnRefusal()
    {
        var result = CommandLineParser.Parse(["--wireguard-private-key=my.key", "--wireguard-private-key"]);

        Assert.AreEqual(SurlExitCode.FailedInit, result.Failure?.ExitCode);
        Assert.DoesNotContain("my.key", result.Failure!.Message);
    }

    [TestMethod]
    public void Combination_OnePeerOnAWireGuardUrl_IsAccepted() =>
        Assert.IsNull(Combination(Apply(new SurlCommandLine(), "wireguard-peer", KeyA), PeerUrl));

    [TestMethod]
    public void Combination_AcceptAnyPeerAloneOnAWireGuardUrl_IsAccepted() =>
        Assert.IsNull(Combination(new SurlCommandLine { WireGuardAcceptAnyPeer = true }, new ListenUrl("http", "127.0.0.1", 80), PeerUrl));

    [TestMethod]
    public void Combination_EveryOptionAtOnce_IsAccepted()
    {
        var line = new SurlCommandLine { WireGuardPrivateKeyFile = "k", WireGuardMtu = 1400, WireGuardSeed = 1, WireGuardAddress = IPAddress.Parse("10.1.0.1") };
        line = Apply(line, "wireguard-peer", KeyA + ",10.1.0.2");
        line = Apply(line, "wireguard-preshared-key", KeyA + "=psk");

        Assert.IsNull(Combination(line, PeerUrl));
    }

    [TestMethod]
    public void Combination_EachOptionAloneWithoutTheUrl_IsRefused()
    {
        var lines = new[]
        {
            new SurlCommandLine { WireGuardPrivateKeyFile = "k" },
            new SurlCommandLine { WireGuardPeers = [new(KeyA, null)] },
            new SurlCommandLine { WireGuardPresharedKeys = [new(KeyA, "f")] },
            new SurlCommandLine { WireGuardAddress = IPAddress.Parse("10.1.0.1") },
            new SurlCommandLine { WireGuardMtu = 1400 },
            new SurlCommandLine { WireGuardAcceptAnyPeer = true },
            new SurlCommandLine { WireGuardSeed = 0 },
        };

        foreach (var line in lines)
        {
            Assert.AreEqual(WireGuardOptionReader.NeedsAListenUrl, Combination(line));
        }
    }

    [TestMethod]
    public void Combination_ADuplicatePeer_IsRefusedEvenWhenSpelledAlike() =>
        Assert.AreEqual(
            WireGuardOptionReader.DuplicatePeer,
            Combination(new SurlCommandLine { WireGuardPeers = [new(KeyA, null), new(KeyA, IPAddress.Parse("10.1.0.2"))] }, PeerUrl));

    [TestMethod]
    public void Combination_TheSixtyFifthPeer_IsRefused()
    {
        var peers = Enumerable.Range(0, 65).Select(n => new ConfiguredWireGuardPeer(Convert.ToBase64String(BitConverter.GetBytes(n).Concat(new byte[28]).ToArray()), null)).ToArray();

        Assert.AreEqual(WireGuardOptionReader.TooManyPeers, Combination(new SurlCommandLine { WireGuardPeers = peers }, PeerUrl));
        Assert.IsNull(Combination(new SurlCommandLine { WireGuardPeers = peers[..64] }, PeerUrl));
    }

    [TestMethod]
    public void Combination_APresharedKeyForAnUnlistedPeer_IsRefused() =>
        Assert.AreEqual(
            WireGuardOptionReader.PresharedKeyForUnlistedPeer,
            Combination(new SurlCommandLine { WireGuardPeers = [new(KeyA, null)], WireGuardPresharedKeys = [new(KeyB, "f")] }, PeerUrl));

    [TestMethod]
    public void Combination_APresharedKeyGivenTwice_IsRefused() =>
        Assert.AreEqual(
            WireGuardOptionReader.DuplicatePresharedKey,
            Combination(new SurlCommandLine { WireGuardPeers = [new(KeyA, null)], WireGuardPresharedKeys = [new(KeyA, "f"), new(KeyA, "g")] }, PeerUrl));

    [TestMethod]
    public void Combination_NoPeerAndNoAcceptAnyPeer_IsRefused() =>
        Assert.AreEqual(WireGuardOptionReader.NeedsAPeer, Combination(new SurlCommandLine { WireGuardMtu = 1400 }, PeerUrl));

    [TestMethod]
    public void Combination_TheTunnelAddressAsAClientAddress_IsRefusedForTheDefaultAndAGivenAddress()
    {
        var clash = new ConfiguredWireGuardPeer(KeyA, IPAddress.Parse("10.77.0.1"));

        Assert.AreEqual(WireGuardOptionReader.TunnelAddressIsAClientAddress, Combination(new SurlCommandLine { WireGuardPeers = [clash] }, PeerUrl));
        Assert.AreEqual(
            WireGuardOptionReader.TunnelAddressIsAClientAddress,
            Combination(new SurlCommandLine { WireGuardPeers = [clash], WireGuardAddress = IPAddress.Parse("10.77.0.1") }, PeerUrl));
        Assert.IsNull(Combination(new SurlCommandLine { WireGuardPeers = [clash], WireGuardAddress = IPAddress.Parse("10.77.0.9") }, PeerUrl));
    }

    [TestMethod]
    public void ConfigFile_WireGuardLines_ReadAsTheCommandLineDoes()
    {
        var result = CommandLineParser.Parse(
            ["-K", "a.cfg", Url],
            [],
            new FakeConfigFileSource(("a.cfg", $"wireguard-peer = {KeyA}\nwireguard-seed = 7\n")));

        Assert.AreEqual(WireGuardOptionReader.NeedsAListenUrl, result.Failure?.Message);
    }
}
