using System.Net;
using System.Threading.Channels;
using Surl.Cli;
using Surl.Core;
using Surl.Extended.Protocol.WireGuard;
using Surl.Protocol.Abstractions;

namespace Surl.Composition;

/// <summary>
/// The WireGuard peer in the composition (ADR-0219 decisions 3, 5 and 8, BL-2713): the key files, the peer built from the options, the key line,
/// the seed's warning, the listen URLs on the tunnel address bound inside the tunnel, and a whole fetch through the tunnel by a test initiator.
/// </summary>
[TestClass]
public sealed class WireGuardTunnelCompositionTests
{
    private static readonly byte[] ClientPrivateKey = [.. Enumerable.Repeat((byte)1, 32)];
    private static readonly string ClientPublicKey = Convert.ToBase64String(WireGuardTestClient.PublicKeyOf(ClientPrivateKey));

    public TestContext TestContext { get; set; } = null!;

    private static SurlCommandLine Parse(params string[] arguments) =>
        CommandLineParser.Parse(["--allow-anonymous", .. arguments], ["wireguard"]).CommandLine
        ?? throw new AssertFailedException("The command line was refused.");

    private static string KeyText(byte fill) => Convert.ToBase64String([.. Enumerable.Repeat(fill, 32)]);

    private static WireGuardTunnelComposition ComposeTunnel(SurlCommandLine commandLine, WireGuardStartKeys? keys = null) =>
        WireGuardTunnelComposition.Compose(commandLine, keys, TimeProvider.System, CryptographicIdentifierRandom.Instance)!;

    [TestMethod]
    public void ReadKeys_NoKeyFiles_HoldsNoKeys()
    {
        var (keys, exitCode, failure) = WireGuardTunnelComposition.ReadKeys(Parse("--wireguard-peer", ClientPublicKey, "wireguard://127.0.0.1:0/"), _ => throw new IOException());

        Assert.AreEqual(SurlExitCode.Ok, exitCode);
        Assert.IsNull(failure);
        Assert.IsNull(keys!.PrivateKey);
        Assert.IsEmpty(keys.PresharedKeys);
    }

    [TestMethod]
    public void ReadKeys_PrivateAndPresharedKeyFiles_HoldTheirKeys()
    {
        var commandLine = Parse(
            "--wireguard-private-key", "peer.key", "--wireguard-peer", ClientPublicKey, "--wireguard-preshared-key", $"{ClientPublicKey}=psk.key", "wireguard://127.0.0.1:0/");

        var (keys, exitCode, failure) = WireGuardTunnelComposition.ReadKeys(
            commandLine, path => System.Text.Encoding.ASCII.GetBytes((path == "peer.key" ? KeyText(7) : KeyText(9)) + "\n"));

        Assert.AreEqual(SurlExitCode.Ok, exitCode);
        Assert.IsNull(failure);
        CollectionAssert.AreEqual(Enumerable.Repeat((byte)7, 32).ToArray(), keys!.PrivateKey);
        CollectionAssert.AreEqual(Enumerable.Repeat((byte)9, 32).ToArray(), keys.PresharedKeys[ClientPublicKey]);
    }

    [TestMethod]
    [DataRow("--wireguard-private-key", "k", false, SurlExitCode.CouldNotReadFile, "(37) --wireguard-private-key: could not read the key file")]
    [DataRow("--wireguard-private-key", "k", true, SurlExitCode.FailedInit, "(2) --wireguard-private-key: the key file must hold one key, 32 bytes of base64 (44 characters)")]
    [DataRow("--wireguard-preshared-key", "psk", false, SurlExitCode.CouldNotReadFile, "(37) --wireguard-preshared-key: could not read the key file")]
    [DataRow("--wireguard-preshared-key", "psk", true, SurlExitCode.FailedInit, "(2) --wireguard-preshared-key: the key file must hold one key, 32 bytes of base64 (44 characters)")]
    public void ReadKeys_AFileThatCannotBeReadOrIsNotAKey_IsRefusedByOptionNameAndNeverNamesTheFileOrItsContent(
        string option, string file, bool readsWrongContent, SurlExitCode expectedExitCode, string expectedMessage)
    {
        var argument = option == "--wireguard-preshared-key" ? $"{ClientPublicKey}={file}" : file;
        var commandLine = Parse("--wireguard-peer", ClientPublicKey, option, argument, "wireguard://127.0.0.1:0/");

        var (keys, exitCode, failure) = WireGuardTunnelComposition.ReadKeys(
            commandLine, _ => readsWrongContent ? "not a key at all"u8.ToArray() : throw new UnauthorizedAccessException());

        Assert.IsNull(keys);
        Assert.AreEqual(expectedExitCode, exitCode);
        Assert.AreEqual(expectedMessage, failure);
    }

    [TestMethod]
    public void ReadKeys_AcceptAnyPeer_IsNotRefused()
    {
        var (keys, exitCode, failure) = WireGuardTunnelComposition.ReadKeys(Parse("--wireguard-accept-any-peer", "wireguard://127.0.0.1:0/"), _ => []);

        Assert.IsNotNull(keys);
        Assert.AreEqual(SurlExitCode.Ok, exitCode);
        Assert.IsNull(failure);
    }

    [TestMethod]
    public void Compose_AcceptAnyPeer_BuildsAPeerThatAcceptsAnyClient()
    {
        Assert.IsTrue(ComposeTunnel(Parse("--wireguard-accept-any-peer", "wireguard://127.0.0.1:0/")).Tunnel.Server.AcceptsAnyPeer);
        Assert.IsFalse(ComposeTunnel(Parse("--wireguard-peer", ClientPublicKey, "wireguard://127.0.0.1:0/")).Tunnel.Server.AcceptsAnyPeer);
    }

    [TestMethod]
    public void WriteLooseningWarning_AcceptAnyPeer_WritesTheConstantWarningFromInfoUpOnAWireGuardLine()
    {
        using var log = new StringWriter();

        WireGuardTunnelComposition.WriteLooseningWarning(Parse("--log-level", "info", "--wireguard-accept-any-peer", "wireguard://127.0.0.1:0/"), log);
        WireGuardTunnelComposition.WriteLooseningWarning(Parse("--log-level", "error", "--wireguard-accept-any-peer", "wireguard://127.0.0.1:0/"), log);
        WireGuardTunnelComposition.WriteLooseningWarning(Parse("--log-level", "info", "--wireguard-accept-any-peer", "wireguard://127.0.0.1:0/", "--wireguard-seed", "3"), log);

        Assert.AreEqual(
            WireGuardTunnelComposition.AcceptAnyPeerWarning + Environment.NewLine
            + WireGuardTunnelComposition.SeedWarning + Environment.NewLine + WireGuardTunnelComposition.AcceptAnyPeerWarning + Environment.NewLine,
            log.ToString());
        Assert.AreEqual("surl: warning: --wireguard-accept-any-peer lets any client open a tunnel", WireGuardTunnelComposition.AcceptAnyPeerWarning);
    }

    [TestMethod]
    public void Compose_NoWireGuardListenUrl_IsNull()
    {
        var tunnel = WireGuardTunnelComposition.Compose(Parse("http://127.0.0.1:0/"), null, TimeProvider.System, CryptographicIdentifierRandom.Instance);

        Assert.IsNull(tunnel);
    }

    [TestMethod]
    public void Compose_WithoutOptions_UsesTheDefaultAddressAndAGeneratedKeyAndSaysSo()
    {
        var tunnel = ComposeTunnel(Parse("--wireguard-peer", ClientPublicKey, "wireguard://127.0.0.1:0/"));

        Assert.IsTrue(tunnel.Tunnel.Listeners.IsTunnelHost("10.77.0.1"));
        Assert.IsTrue(tunnel.IsKeyGenerated);
        Assert.AreEqual("wireguard public key: " + Convert.ToBase64String(tunnel.Tunnel.Server.PublicKey), tunnel.FormatPublicKeyLine());
    }

    [TestMethod]
    public void Compose_PrivateKeyFromAFile_UsesItAndWritesNoKeyLine()
    {
        var keys = new WireGuardStartKeys([.. Enumerable.Repeat((byte)7, 32)], new Dictionary<string, byte[]>());

        var tunnel = ComposeTunnel(Parse("--wireguard-address", "10.99.0.1", "--wireguard-mtu", "1200", "--wireguard-peer", ClientPublicKey, "wireguard://127.0.0.1:0/"), keys);

        Assert.IsFalse(tunnel.IsKeyGenerated);
        Assert.IsNull(tunnel.FormatPublicKeyLine());
        Assert.IsTrue(tunnel.Tunnel.Listeners.IsTunnelHost("10.99.0.1"));
        Assert.IsFalse(tunnel.Tunnel.Listeners.IsTunnelHost("10.77.0.1"));
        CollectionAssert.AreEqual(new WireGuardProtocolServer([.. Enumerable.Repeat((byte)7, 32)], [], new CryptographicWireGuardRandom()).PublicKey, tunnel.Tunnel.Server.PublicKey);
    }

    [TestMethod]
    public void Compose_SameSeed_GivesTheSameGeneratedKey()
    {
        var commandLine = Parse("--wireguard-seed", "5", "--wireguard-peer", ClientPublicKey, "wireguard://127.0.0.1:0/");
        var other = Parse("--wireguard-seed", "6", "--wireguard-peer", ClientPublicKey, "wireguard://127.0.0.1:0/");

        CollectionAssert.AreEqual(ComposeTunnel(commandLine).Tunnel.Server.PublicKey, ComposeTunnel(commandLine).Tunnel.Server.PublicKey);
        CollectionAssert.AreNotEqual(ComposeTunnel(commandLine).Tunnel.Server.PublicKey, ComposeTunnel(other).Tunnel.Server.PublicKey);
    }

    [TestMethod]
    public void WriteLooseningWarning_SeedOnAWireGuardLine_WritesTheConstantWarningFromInfoUp()
    {
        using var log = new StringWriter();

        WireGuardTunnelComposition.WriteLooseningWarning(Parse("--log-level", "info", "--wireguard-seed", "5", "--wireguard-peer", ClientPublicKey, "wireguard://127.0.0.1:0/"), log);

        Assert.AreEqual(WireGuardTunnelComposition.SeedWarning + Environment.NewLine, log.ToString());
    }

    [TestMethod]
    public void WriteLooseningWarning_NoSeedNoWireGuardOrBelowInfo_WritesNothing()
    {
        using var log = new StringWriter();

        WireGuardTunnelComposition.WriteLooseningWarning(Parse("--log-level", "info", "--wireguard-peer", ClientPublicKey, "wireguard://127.0.0.1:0/"), log);
        WireGuardTunnelComposition.WriteLooseningWarning(Parse("--log-level", "info", "http://127.0.0.1:0/"), log);
        WireGuardTunnelComposition.WriteLooseningWarning(Parse("--log-level", "error", "--wireguard-seed", "5", "--wireguard-peer", ClientPublicKey, "wireguard://127.0.0.1:0/"), log);

        Assert.AreEqual(string.Empty, log.ToString());
    }

    [TestMethod]
    public async Task ComposeAsync_ServedWithPeerAndPresharedKeyAndAKeyFile_BuildsThePeerFromThem()
    {
        var seams = new StartTestSeams(new FakeListenerFactory()).Seams with
        {
            AreExtensionsTurnedOn = true,
            ReadStartFile = path => System.Text.Encoding.ASCII.GetBytes(path == "peer.key" ? KeyText(7) : KeyText(9)),
        };
        var commandLine = Parse(
            "--wireguard-private-key", "peer.key", "--wireguard-peer", ClientPublicKey, "--wireguard-preshared-key", $"{ClientPublicKey}=psk.key", "wireguard://127.0.0.1:0/");

        var start = await SurlServerComposition.ComposeAsync(commandLine, seams, TestContext.CancellationToken);

        await using var serving = start.Serving!;
        CollectionAssert.AreEqual(
            new WireGuardProtocolServer([.. Enumerable.Repeat((byte)7, 32)], [], new CryptographicWireGuardRandom()).PublicKey,
            serving.Servers.OfType<WireGuardProtocolServer>().Single().PublicKey);
    }

    [TestMethod]
    public async Task ComposeAsync_UnreadableKeyFile_RefusesTheStartWithItsExitCode()
    {
        var seams = new StartTestSeams(new FakeListenerFactory()).Seams with
        {
            AreExtensionsTurnedOn = true,
            ReadStartFile = _ => throw new IOException(),
        };

        var start = await SurlServerComposition.ComposeAsync(
            Parse("--wireguard-private-key", "peer.key", "--wireguard-peer", ClientPublicKey, "wireguard://127.0.0.1:0/"), seams, TestContext.CancellationToken);

        Assert.IsNull(start.Serving);
        Assert.AreEqual(SurlExitCode.CouldNotReadFile, start.Failure!.ExitCode);
    }

    [TestMethod]
    public async Task ServeAsync_ListenUrlOnTheTunnelAddress_BindsInsideTheTunnelAndTheOthersThroughTheSocketFactory()
    {
        var seams = new StartTestSeams(new FakeListenerFactory()).Seams with { AreExtensionsTurnedOn = true };
        var commandLine = Parse("--wireguard-peer", ClientPublicKey, "wireguard://127.0.0.1:0/", "http://10.77.0.1:80/", "http://127.0.0.1:0/");
        var start = await SurlServerComposition.ComposeAsync(commandLine, seams, TestContext.CancellationToken);
        await using var serving = start.Serving!;
        using var log = new StringWriter();
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CancellationToken);
        var bound = new TaskCompletionSource<IReadOnlyList<ListenUrl>>(TaskCreationOptions.RunContinuationsAsynchronously);

        var serve = serving.ServeAsync(StartTestSeams.Outputs(log, listenUrls => bound.TrySetResult(listenUrls)), stop.Token);
        var listenUrls = await bound.Task.WaitAsync(TestContext.CancellationToken);
        await stop.CancelAsync();
        await serve;

        Assert.AreEqual(80, listenUrls.Single(url => url.Host == "10.77.0.1").BoundPort);
        Assert.AreEqual(FakeListenerFactory.BoundPort, listenUrls.Single(url => url.Scheme == "http" && url.Host == "127.0.0.1").BoundPort);
        StringAssert.Contains(log.ToString(), "wireguard public key: " + Convert.ToBase64String(serving.Servers.OfType<WireGuardProtocolServer>().Single().PublicKey));
        Assert.AreEqual(Convert.ToBase64String(serving.Servers.OfType<WireGuardProtocolServer>().Single().PublicKey), serving.WireGuardPublicKey);
    }

    [TestMethod]
    [Timeout(30000, CooperativeCancellation = true)]
    public async Task ServeAsync_TestInitiatorHandshakesAndFetchesAFileThroughTheTunnel_ReadsTheFile()
    {
        var datagramFlows = Channel.CreateUnbounded<IDatagramFlow>();
        var seams = new StartTestSeams(new FakeListenerFactory { DatagramFlows = datagramFlows }).Seams with { AreExtensionsTurnedOn = true };
        var commandLine = Parse(
            "--seed", "content:put_file;request_path=/a.txt;contents=hello through the tunnel",
            "--wireguard-peer", $"{ClientPublicKey},10.77.0.2", "wireguard://127.0.0.1:0/", "http://10.77.0.1:80/");
        var start = await SurlServerComposition.ComposeAsync(commandLine, seams, TestContext.CancellationToken);
        await using var serving = start.Serving!;
        var peerPublicKey = serving.Servers.OfType<WireGuardProtocolServer>().Single().PublicKey;
        var client = new WireGuardTestClient(ClientPrivateKey, peerPublicKey);
        using var log = new StringWriter();
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CancellationToken);
        var bound = new TaskCompletionSource<IReadOnlyList<ListenUrl>>(TaskCreationOptions.RunContinuationsAsynchronously);
        var serve = serving.ServeAsync(StartTestSeams.Outputs(log, listenUrls => bound.TrySetResult(listenUrls)), stop.Token);
        await bound.Task.WaitAsync(TestContext.CancellationToken);

        await datagramFlows.Writer.WriteAsync(client.Flow, TestContext.CancellationToken);
        await client.FinishHandshakeAsync(TestContext.CancellationToken);
        var reply = await client.RequestAsync(80, "GET /a.txt HTTP/1.1\r\nHost: 10.77.0.1\r\nConnection: close\r\n\r\n", "hello through the tunnel", TestContext.CancellationToken);

        StringAssert.StartsWith(reply, "HTTP/1.1 200");
        await stop.CancelAsync();
        await serve;
    }

    [TestMethod]
    [Timeout(30000, CooperativeCancellation = true)]
    public async Task ServeAsync_UnlistedInitiatorWithAcceptAnyPeer_HandshakesAndFetchesAFileThroughTheTunnel()
    {
        var datagramFlows = Channel.CreateUnbounded<IDatagramFlow>();
        var seams = new StartTestSeams(new FakeListenerFactory { DatagramFlows = datagramFlows }).Seams with { AreExtensionsTurnedOn = true };
        var commandLine = Parse(
            "--seed", "content:put_file;request_path=/a.txt;contents=hello any peer",
            "--wireguard-accept-any-peer", "wireguard://127.0.0.1:0/", "http://10.77.0.1:80/");
        var start = await SurlServerComposition.ComposeAsync(commandLine, seams, TestContext.CancellationToken);
        await using var serving = start.Serving!;
        var client = new WireGuardTestClient(ClientPrivateKey, serving.Servers.OfType<WireGuardProtocolServer>().Single().PublicKey);
        using var log = new StringWriter();
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CancellationToken);
        var bound = new TaskCompletionSource<IReadOnlyList<ListenUrl>>(TaskCreationOptions.RunContinuationsAsynchronously);
        var serve = serving.ServeAsync(StartTestSeams.Outputs(log, listenUrls => bound.TrySetResult(listenUrls)), stop.Token);
        await bound.Task.WaitAsync(TestContext.CancellationToken);

        await datagramFlows.Writer.WriteAsync(client.Flow, TestContext.CancellationToken);
        await client.FinishHandshakeAsync(TestContext.CancellationToken);
        var reply = await client.RequestAsync(80, "GET /a.txt HTTP/1.1\r\nHost: 10.77.0.1\r\nConnection: close\r\n\r\n", "hello any peer", TestContext.CancellationToken);

        StringAssert.StartsWith(reply, "HTTP/1.1 200");
        StringAssert.Contains(log.ToString(), WireGuardTunnelComposition.AcceptAnyPeerWarning);
        await stop.CancelAsync();
        await serve;
    }

    [TestMethod]
    [Timeout(30000, CooperativeCancellation = true)]
    public async Task ServeAsync_UnlistedInitiatorWithoutAcceptAnyPeer_IsRefusedAndGetsNoAnswer()
    {
        var datagramFlows = Channel.CreateUnbounded<IDatagramFlow>();
        var seams = new StartTestSeams(new FakeListenerFactory { DatagramFlows = datagramFlows }).Seams with { AreExtensionsTurnedOn = true };
        var commandLine = Parse("--wireguard-peer", KeyText(4), "wireguard://127.0.0.1:0/", "http://10.77.0.1:80/");
        var start = await SurlServerComposition.ComposeAsync(commandLine, seams, TestContext.CancellationToken);
        await using var serving = start.Serving!;
        await using var events = serving.Events.Subscribe(new SurlEventSubscriptionOptions());
        var client = new WireGuardTestClient(ClientPrivateKey, serving.Servers.OfType<WireGuardProtocolServer>().Single().PublicKey);
        using var log = new StringWriter();
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CancellationToken);
        var bound = new TaskCompletionSource<IReadOnlyList<ListenUrl>>(TaskCreationOptions.RunContinuationsAsynchronously);
        var serve = serving.ServeAsync(StartTestSeams.Outputs(log, listenUrls => bound.TrySetResult(listenUrls)), stop.Token);
        await bound.Task.WaitAsync(TestContext.CancellationToken);

        await datagramFlows.Writer.WriteAsync(client.Flow, TestContext.CancellationToken);
        LoginJudgedEvent? judged = null;
        await foreach (var surlEvent in events.ReadAllAsync(TestContext.CancellationToken))
        {
            if (surlEvent is LoginJudgedEvent login)
            {
                judged = login;
                break;
            }
        }

        Assert.IsFalse(judged!.IsAccepted);
        Assert.DoesNotContain(WireGuardTunnelComposition.AcceptAnyPeerWarning, log.ToString());
        await stop.CancelAsync();
        await serve;
    }
}
