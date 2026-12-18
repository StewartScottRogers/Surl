using System.Net;
using Surl.Cli;
using Surl.Core;
using Surl.Extended.Protocol.Masque;
using Surl.Networking;
using Surl.Protocol.Abstractions;

namespace Surl.Composition;

/// <summary>
/// The MASQUE CONNECT-IP tunnel in the composition (ADR-0216 decision 5, BL-2883): the addresses the options give, the listen URLs on the
/// tunnel address bound inside the tunnel and every other through the socket factory, and the stores both share.
/// </summary>
[TestClass]
public sealed class MasqueTunnelCompositionTests
{
    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public void Compose_NoMasqueListenUrl_IsNull()
    {
        var commandLine = StartTestSeams.Parse("--allow-anonymous", "http://127.0.0.1:0/");

        var tunnel = MasqueTunnelComposition.Compose(commandLine, TimeProvider.System, CryptographicIdentifierRandom.Instance);

        Assert.IsNull(tunnel);
    }

    [TestMethod]
    public void Compose_MasqueListenUrlWithoutOptions_UsesTheDefaultAddresses()
    {
        var commandLine = ParseMasque("masque://127.0.0.1:0/");

        var tunnel = MasqueTunnelComposition.Compose(commandLine, TimeProvider.System, CryptographicIdentifierRandom.Instance)!;

        Assert.AreEqual(IPAddress.Parse("10.78.0.1"), tunnel.Settings.TunnelAddress);
        Assert.AreEqual(IPAddress.Parse("10.78.0.2"), tunnel.Settings.ClientAddress);
        Assert.IsTrue(tunnel.Listeners.IsTunnelHost("10.78.0.1"));
    }

    [TestMethod]
    public void Compose_NoAllowOrigin_AdmitsLoopbackOnly()
    {
        var tunnel = MasqueTunnelComposition.Compose(ParseMasque("masque://127.0.0.1:0/"), TimeProvider.System, CryptographicIdentifierRandom.Instance)!;

        CollectionAssert.AreEqual(
            new[] { "127.0.0.0/8" },
            tunnel.Settings.AllowedRanges.Select(range => $"{range.Network}/{range.PrefixLength}").ToArray());
    }

    [TestMethod]
    public void Compose_AllowOriginRanges_AreAddedToLoopbackInOrder()
    {
        var commandLine = ParseMasque("--proxy-allow-origin", "192.0.2.0/24", "--proxy-allow-origin", "2001:db8::/32", "masque://127.0.0.1:0/");

        var tunnel = MasqueTunnelComposition.Compose(commandLine, TimeProvider.System, CryptographicIdentifierRandom.Instance)!;

        CollectionAssert.AreEqual(
            new[] { "127.0.0.0/8", "192.0.2.0/24", "2001:db8::/32" },
            tunnel.Settings.AllowedRanges.Select(range => $"{range.Network}/{range.PrefixLength}").ToArray());
    }

    [TestMethod]
    public void Compose_AllowOriginStar_AdmitsEveryAddressOfBothFamilies()
    {
        var commandLine = ParseMasque("--proxy-allow-origin", "*", "masque://127.0.0.1:0/");

        var tunnel = MasqueTunnelComposition.Compose(commandLine, TimeProvider.System, CryptographicIdentifierRandom.Instance)!;

        CollectionAssert.AreEqual(
            new[] { "127.0.0.0/8", "0.0.0.0/0", "::/0" },
            tunnel.Settings.AllowedRanges.Select(range => $"{range.Network}/{range.PrefixLength}").ToArray());
    }

    [TestMethod]
    public void WriteLooseningWarning_AllowOriginWithMasque_NamesTheRanges()
    {
        var commandLine = ParseMasque("--log-level", "info", "--proxy-allow-origin", "192.0.2.0/24", "--proxy-allow-origin", "*", "masque://127.0.0.1:0/");
        using var log = new StringWriter();

        MasqueTunnelComposition.WriteLooseningWarning(commandLine, log);

        Assert.AreEqual(
            "surl: warning: --proxy-allow-origin: the MASQUE tunnel relays to 192.0.2.0/24, * as well as loopback" + Environment.NewLine,
            log.ToString());
    }

    [TestMethod]
    public void WriteLooseningWarning_NoAllowOriginOrNoMasqueOrBelowInfo_WritesNothing()
    {
        using var log = new StringWriter();

        MasqueTunnelComposition.WriteLooseningWarning(ParseMasque("--log-level", "info", "masque://127.0.0.1:0/"), log);
        MasqueTunnelComposition.WriteLooseningWarning(
            CommandLineParser.Parse(["--allow-anonymous", "--log-level", "info", "--proxy-allow-origin", "192.0.2.0/24", "http://127.0.0.1:0/"]).CommandLine!, log);
        MasqueTunnelComposition.WriteLooseningWarning(
            ParseMasque("--log-level", "error", "--proxy-allow-origin", "192.0.2.0/24", "masque://127.0.0.1:0/"), log);

        Assert.AreEqual(string.Empty, log.ToString());
    }

    [TestMethod]
    public void Compose_BothAddressOptions_BuildTheSettingsAndTheListenersFromThem()
    {
        var commandLine = ParseMasque("--masque-address", "10.99.0.1", "--masque-client-address", "10.99.0.2", "masque://127.0.0.1:0/");

        var tunnel = MasqueTunnelComposition.Compose(commandLine, TimeProvider.System, CryptographicIdentifierRandom.Instance)!;

        Assert.AreEqual(IPAddress.Parse("10.99.0.1"), tunnel.Settings.TunnelAddress);
        Assert.AreEqual(IPAddress.Parse("10.99.0.2"), tunnel.Settings.ClientAddress);
        Assert.IsTrue(tunnel.Listeners.IsTunnelHost("10.99.0.1"));
        Assert.IsFalse(tunnel.Listeners.IsTunnelHost("10.78.0.1"));
    }

    [TestMethod]
    public async Task ServeAsync_ListenUrlOnTheMasqueAddress_BindsInsideTheTunnelAndTheOthersThroughTheSocketFactory()
    {
        var bound = await ServeAndReadBoundListenUrlsAsync("masque://127.0.0.1:0/", "http://10.78.0.1:80/", "http://127.0.0.1:0/");

        Assert.AreEqual(80, bound.Single(url => url.Host == "10.78.0.1").BoundPort);
        Assert.AreEqual(FakeListenerFactory.BoundPort, bound.Single(url => url.Scheme == "http" && url.Host == "127.0.0.1").BoundPort);
        Assert.AreEqual(FakeListenerFactory.BoundPort, bound.Single(url => url.Scheme == "masque").BoundPort);
    }

    [TestMethod]
    public async Task ServeAsync_ListenUrlOnTheMasqueAddressTheOptionGives_BindsInsideTheTunnelAndTheDefaultAddressDoesNot()
    {
        var bound = await ServeAndReadBoundListenUrlsAsync(
            "--masque-address", "10.99.0.1", "--masque-client-address", "10.99.0.2", "masque://127.0.0.1:0/", "http://10.99.0.1:0/", "http://10.78.0.1:0/");

        Assert.AreEqual(MasqueTunnelListeners.FirstEphemeralPort, bound.Single(url => url.Host == "10.99.0.1").BoundPort);
        Assert.AreEqual(FakeListenerFactory.BoundPort, bound.Single(url => url.Host == "10.78.0.1").BoundPort);
    }

    [TestMethod]
    public async Task ServeAsync_TunnelAndLoopbackListenUrls_AreServedByTheInstancesOneHttpServer()
    {
        var seams = new StartTestSeams(new FakeListenerFactory()).Seams with { AreExtensionsTurnedOn = true };
        var commandLine = ParseMasque("masque://127.0.0.1:0/", "http://10.78.0.1:80/", "http://127.0.0.1:0/");

        var start = await SurlServerComposition.ComposeAsync(commandLine, seams, TestContext.CancellationToken);

        await using var serving = start.Serving!;
        Assert.HasCount(1, serving.Servers.Where(server => server.Schemes.Contains("http")));
        Assert.HasCount(2, serving.Servers.Where(server => server.Schemes.Contains("masque")));
    }

    [TestMethod]
    public async Task ServeAsync_NoMasqueListenUrl_BindsEverythingThroughTheSocketFactory()
    {
        var bound = await ServeAndReadBoundListenUrlsAsync("http://10.78.0.1:80/");

        Assert.AreEqual(FakeListenerFactory.BoundPort, bound.Single().BoundPort);
    }

    [TestMethod]
    public async Task ComposeAsync_SelfSigned_GivesTheTunnelUpgraderTheServerTlsSettings()
    {
        var seams = new StartTestSeams(new FakeListenerFactory()).Seams with { AreExtensionsTurnedOn = true };
        var commandLine = ParseMasque("masque://127.0.0.1:0/");

        var start = await SurlServerComposition.ComposeAsync(commandLine, seams, TestContext.CancellationToken);

        await using var serving = start.Serving!;
        var upgrader = serving.MasqueTunnel!.TlsUpgrader;
        using var notAHandshake = new MemoryStream();
        var failure = await CatchAsync(() => upgrader.UpgradeAsync(notAHandshake, new ListenUrl("https", "10.78.0.1", 443), TestContext.CancellationToken));
        Assert.IsNotNull(failure);
        Assert.IsNotInstanceOfType<NotSupportedException>(failure);
    }

    [TestMethod]
    public async Task UpgradeAsync_NoSettingsGiven_IsNotSupported()
    {
        var upgrader = new DeferredTlsStreamUpgrader();
        upgrader.Use(null);
        using var transport = new MemoryStream();

        await Assert.ThrowsExactlyAsync<NotSupportedException>(
            () => upgrader.UpgradeAsync(transport, new ListenUrl("https", "10.78.0.1", 443), TestContext.CancellationToken));
    }

    [TestMethod]
    public async Task Factory_EachKindOfListener_GoesToTheTunnelForTheTunnelAddressAndToTheSocketsForAnyOther()
    {
        var sockets = new FakeListenerFactory();
        var tunnel = new MasqueTunnelListeners(MasqueIpSettings.Default, TimeProvider.System, CryptographicIdentifierRandom.Instance);
        var factory = new TunnelRoutingListenerFactory(sockets, tunnel);

        var tunnelConnections = await factory.StartConnectionListenerAsync(new ListenUrl("http", "10.78.0.1", 80), TestContext.CancellationToken);
        var socketConnections = await factory.StartConnectionListenerAsync(new ListenUrl("http", "127.0.0.1", 0), TestContext.CancellationToken);
        var tunnelDatagrams = await factory.StartDatagramListenerAsync(new ListenUrl("dns", "10.78.0.1", 53), TestContext.CancellationToken);
        var socketDatagrams = await factory.StartDatagramListenerAsync(new ListenUrl("dns", "127.0.0.1", 0), TestContext.CancellationToken);
        var tunnelShared = await factory.StartSharedPortListenersAsync(new ListenUrl("https", "10.78.0.1", 443), TestContext.CancellationToken);
        var socketShared = await factory.StartSharedPortListenersAsync(new ListenUrl("https", "127.0.0.1", 0), TestContext.CancellationToken);

        Assert.AreEqual(80, tunnelConnections.ListenUrl.BoundPort);
        Assert.AreEqual(FakeListenerFactory.BoundPort, socketConnections.ListenUrl.BoundPort);
        Assert.AreEqual(53, tunnelDatagrams.ListenUrl.BoundPort);
        Assert.AreEqual(FakeListenerFactory.BoundPort, socketDatagrams.ListenUrl.BoundPort);
        Assert.AreEqual(443, tunnelShared.ConnectionListener.ListenUrl.BoundPort);
        Assert.AreEqual(FakeListenerFactory.BoundPort, socketShared.ConnectionListener.ListenUrl.BoundPort);
    }

    private SurlCommandLine ParseMasque(params string[] arguments) =>
        CommandLineParser.Parse(["--allow-anonymous", "--self-signed", .. arguments], ["masque"]).CommandLine
        ?? throw new AssertFailedException("The command line was refused.");

    private async Task<IReadOnlyList<ListenUrl>> ServeAndReadBoundListenUrlsAsync(params string[] arguments)
    {
        var seams = new StartTestSeams(new FakeListenerFactory()).Seams with { AreExtensionsTurnedOn = true };
        var start = await SurlServerComposition.ComposeAsync(ParseMasque(arguments), seams, TestContext.CancellationToken);
        await using var serving = start.Serving!;
        using var log = new StringWriter();
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CancellationToken);
        var bound = new TaskCompletionSource<IReadOnlyList<ListenUrl>>(TaskCreationOptions.RunContinuationsAsynchronously);

        var serve = serving.ServeAsync(StartTestSeams.Outputs(log, listenUrls => bound.TrySetResult(listenUrls)), stop.Token);
        var listenUrls = await bound.Task.WaitAsync(TestContext.CancellationToken);
        await stop.CancelAsync();
        await serve;

        return listenUrls;
    }

    private static async Task<Exception?> CatchAsync(Func<Task> action)
    {
        try
        {
            await action();
            return null;
        }
        catch (Exception exception)
        {
            return exception;
        }
    }
}
