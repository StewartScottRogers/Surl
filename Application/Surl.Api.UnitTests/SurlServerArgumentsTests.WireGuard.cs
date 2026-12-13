namespace Surl.Api;

// BL-2714: the WireGuard members of SurlServerOptions are the --wireguard-* options (ADR-0219 decisions 3 and 7).
public sealed partial class SurlServerArgumentsTests
{
    private const string WireGuardClientKey = "AQIDBAUGBwgJCgsMDQ4PEBESExQVFhcYGRobHB0eHyA=";
    private const string WireGuardSecondClientKey = "ICEiIyQlJicoKSorLC0uLzAxMjM0NTY3ODk6Ozw9Pj8=";

    [TestMethod]
    public void Compose_EveryWireGuardMember_ComposesItsOptionAndNeverTheKeyText()
    {
        var options = ApiTestSeams.Options("wireguard://127.0.0.1:0/");
        options.WireGuardPrivateKey = "private-key-text";
        options.WireGuardPeers.Add(new SurlWireGuardPeer(WireGuardClientKey) { ClientAddress = "10.77.0.2", PresharedKey = "preshared-key-text" });
        options.WireGuardPeers.Add(new SurlWireGuardPeer(WireGuardSecondClientKey));
        options.WireGuardAddress = "10.80.0.1";
        options.WireGuardMtu = 1280;
        options.WireGuardAcceptAnyPeer = true;
        options.WireGuardSeed = 7;

        var arguments = SurlServerArguments.Compose(options).ToList();

        var start = arguments.IndexOf("--wireguard-private-key");
        CollectionAssert.AreEqual(
            new[]
            {
                "--wireguard-private-key", "surl-api-wireguard-private-key.txt",
                "--wireguard-peer", $"{WireGuardClientKey},10.77.0.2",
                "--wireguard-preshared-key", $"{WireGuardClientKey}=surl-api-wireguard-preshared-key-0.txt",
                "--wireguard-peer", WireGuardSecondClientKey,
                "--wireguard-address", "10.80.0.1",
                "--wireguard-mtu", "1280",
                "--wireguard-accept-any-peer",
                "--wireguard-seed", "7",
            },
            arguments.GetRange(start, 15));
        Assert.DoesNotContain(word => word.Contains("key-text", StringComparison.Ordinal), arguments);
    }

    [TestMethod]
    public void Compose_NoWireGuardMember_AddsNoWireGuardWord()
    {
        var arguments = SurlServerArguments.Compose(ApiTestSeams.Options(HttpListenUrl)).ToList();

        Assert.DoesNotContain(word => word.StartsWith("--wireguard", StringComparison.Ordinal), arguments);
    }

    [TestMethod]
    public void ThrowIfMisused_WireGuardPeerToString_NamesThePublicKeyAndNotThePresharedKey()
    {
        var peer = new SurlWireGuardPeer(WireGuardClientKey) { PresharedKey = "preshared-key-text" };

        Assert.AreEqual($"SurlWireGuardPeer({WireGuardClientKey})", peer.ToString());
    }

    [TestMethod]
    public void ThrowIfMisused_ValidWireGuardMembers_AreAccepted()
    {
        var options = ApiTestSeams.Options("wireguard://127.0.0.1:0/");
        options.WireGuardPrivateKey = WireGuardClientKey;
        options.WireGuardAddress = "10.80.0.1";
        options.WireGuardPeers.Add(new SurlWireGuardPeer(WireGuardClientKey));
        options.WireGuardPeers.Add(new SurlWireGuardPeer(WireGuardSecondClientKey) { PresharedKey = WireGuardClientKey });

        SurlServerArguments.ThrowIfMisused(options);
    }

    [TestMethod]
    [DataRow("WireGuardPrivateKey")]
    [DataRow("WireGuardAddress")]
    public void ThrowIfMisused_BlankWireGuardText_IsAnArgumentExceptionNamingTheProperty(string property)
    {
        var options = ApiTestSeams.Options("wireguard://127.0.0.1:0/");
        if (property == "WireGuardPrivateKey")
        {
            options.WireGuardPrivateKey = " ";
        }
        else
        {
            options.WireGuardAddress = "";
        }

        var exception = Assert.ThrowsExactly<ArgumentException>(() => SurlServerArguments.ThrowIfMisused(options));

        StringAssert.Contains(exception.Message, property);
    }

    [TestMethod]
    public void ThrowIfMisused_WireGuardPeerHoldingNullOrNoPublicKey_IsAnArgumentException()
    {
        var withNull = ApiTestSeams.Options("wireguard://127.0.0.1:0/");
        withNull.WireGuardPeers.Add(null!);
        var withoutKey = ApiTestSeams.Options("wireguard://127.0.0.1:0/");
        withoutKey.WireGuardPeers.Add(new SurlWireGuardPeer(null!));

        StringAssert.Contains(Assert.ThrowsExactly<ArgumentException>(() => SurlServerArguments.ThrowIfMisused(withNull)).Message, "WireGuardPeers");
        StringAssert.Contains(Assert.ThrowsExactly<ArgumentException>(() => SurlServerArguments.ThrowIfMisused(withoutKey)).Message, "WireGuardPeers");
    }

    [TestMethod]
    public void ThrowIfMisused_BlankWireGuardPresharedKey_IsAnArgumentExceptionNamingTheProperty()
    {
        var options = ApiTestSeams.Options("wireguard://127.0.0.1:0/");
        options.WireGuardPeers.Add(new SurlWireGuardPeer(WireGuardClientKey) { PresharedKey = "" });

        var exception = Assert.ThrowsExactly<ArgumentException>(() => SurlServerArguments.ThrowIfMisused(options));

        StringAssert.Contains(exception.Message, "PresharedKey");
    }

    [TestMethod]
    public void ReadStartFileWithKeys_KeysHeldInMemory_AreAnsweredByTheirPathsAndOtherPathsGoOn()
    {
        var options = ApiTestSeams.Options("wireguard://127.0.0.1:0/");
        options.WireGuardPrivateKey = "private";
        options.WireGuardPeers.Add(new SurlWireGuardPeer(WireGuardClientKey));
        options.WireGuardPeers.Add(new SurlWireGuardPeer(WireGuardSecondClientKey) { PresharedKey = "preshared" });

        var read = WireGuardArguments.ReadStartFileWithKeys(options, path => System.Text.Encoding.ASCII.GetBytes("other:" + path))!;

        Assert.AreEqual("private", System.Text.Encoding.ASCII.GetString(read(WireGuardArguments.PrivateKeyPath)));
        Assert.AreEqual("preshared", System.Text.Encoding.ASCII.GetString(read("surl-api-wireguard-preshared-key-1.txt")));
        Assert.AreEqual("other:x.key", System.Text.Encoding.ASCII.GetString(read("x.key")));
    }

    [TestMethod]
    public void ReadStartFileWithKeys_KeysHeldInMemoryAndNoReaderBefore_FallsBackToTheDisk()
    {
        var options = ApiTestSeams.Options("wireguard://127.0.0.1:0/");
        options.WireGuardPrivateKey = "private";

        var read = WireGuardArguments.ReadStartFileWithKeys(options, null)!;

        Assert.ThrowsExactly<FileNotFoundException>(() => read("surl-api-no-such-wireguard-file.key"));
    }

    [TestMethod]
    public void ReadStartFileWithKeys_NoKeyHeld_ReturnsTheReaderUntouched()
    {
        Func<string, byte[]> before = _ => [];

        Assert.AreSame(before, WireGuardArguments.ReadStartFileWithKeys(ApiTestSeams.Options(HttpListenUrl), before));
    }
}
