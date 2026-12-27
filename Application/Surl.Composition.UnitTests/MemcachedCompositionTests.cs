using System.Text;
using Surl.Cli;
using Surl.Extended.Protocol.Memcached;
using Surl.Protocol.Abstractions;

namespace Surl.Composition;

/// <summary>
/// What the composition does for <c>memcached</c> and <c>memcacheds</c> (ADR-0234 decisions 1, 5, 10 and 11): the
/// ports, the login, the refusals, the one server over one set of items and the <c>memcached</c> store.
/// </summary>
[TestClass]
public sealed class MemcachedCompositionTests
{
    private const string ListenUrl = "memcached://127.0.0.1:0";
    private const string Login = "set auth 0 0 12\r\nalice s3cret\r\n";
    private const string Unauthenticated = "CLIENT_ERROR unauthenticated\r\n";
    private const string AuthenticationFailure = "CLIENT_ERROR authentication failure\r\n";

    public TestContext TestContext { get; set; } = null!;

    private static SurlCommandLine Parse(params string[] args)
    {
        var result = CommandLineParser.Parse(args, ["memcached", "memcacheds", "redis"]);
        return result.CommandLine ?? throw new AssertFailedException(result.Failure!.Message);
    }

    [TestMethod]
    [DataRow("memcached")]
    [DataRow("memcacheds")]
    public void Parse_NoPort_ListensAtPort11211(string scheme) =>
        Assert.AreEqual(11211, Parse("--self-signed", $"{scheme}://127.0.0.1").ListenUrls[0].Port);

    [TestMethod]
    public async Task ComposeAsync_BothSchemesOnPortZero_Starts()
    {
        var start = await ComposeAsync("--self-signed", ListenUrl, "memcacheds://127.0.0.1:0");

        Assert.IsNull(start.Failure);
        await start.Serving!.DisposeAsync();
    }

    [TestMethod]
    public async Task ComposeAsync_MemcachedsWithoutACertificate_IsRefusedCertificateProblem()
    {
        var start = await ComposeAsync("memcacheds://127.0.0.1:0");

        Assert.AreEqual(SurlExitCode.CertificateProblem, start.Failure!.ExitCode);
        CollectionAssert.AreEqual(
            new[] { "(58) memcacheds://127.0.0.1:0/ needs a certificate: give --cert <file>, or --self-signed for a throwaway one" },
            start.Failure.Lines.ToArray());
    }

    [TestMethod]
    [DataRow(new[] { ListenUrl }, "get k\r\n" + Login + "get k\r\n", Unauthenticated + AuthenticationFailure + Unauthenticated, DisplayName = "Clear text is refused by default")]
    [DataRow(new[] { "--user", "alice:s3cret", ListenUrl }, "get k\r\n" + Login, Unauthenticated + AuthenticationFailure, DisplayName = "An account, still refused in clear text")]
    [DataRow(new[] { "--user", "alice:s3cret", "--allow-plaintext-auth", ListenUrl }, "get k\r\n" + Login + "get k\r\n", Unauthenticated + "STORED\r\nEND\r\n", DisplayName = "Logs in")]
    [DataRow(new[] { "--allow-anonymous", ListenUrl }, "get k\r\n", "END\r\n", DisplayName = "No login needed")]
    [DataRow(new[] { "--allow-anonymous", "--user", "alice:s3cret", ListenUrl }, Login + "get auth\r\n", AuthenticationFailure + "END\r\n", DisplayName = "A right password in clear text is refused and not stored")]
    [DataRow(new[] { "--allow-anonymous", "--user", "alice:s3cret", "--allow-plaintext-auth", ListenUrl }, Login + "get auth\r\n", "STORED\r\nEND\r\n", DisplayName = "A right login under the key auth is not stored")]
    [DataRow(new[] { "--allow-anonymous", "--max-filesize", "1", ListenUrl }, "set k 0 0 2\r\nvv\r\n", "SERVER_ERROR object too large for cache\r\n", DisplayName = "--max-filesize lowers the value limit")]
    public async Task ServeAsync_EachCommandLine_AnswersWithItsRefusalOrReply(string[] args, string sent, string answered)
    {
        var connection = new FakeConnection(Encoding.ASCII.GetBytes(sent));
        var factory = new FakeListenerFactory
        {
            ConnectionsByScheme = new Dictionary<string, Task<FakeConnection>> { ["memcached"] = Task.FromResult(connection) },
        };
        var seams = new StartTestSeams(factory).Seams with { AreExtensionsTurnedOn = true };
        var start = await SurlServerComposition.ComposeAsync(Parse(args), seams, TestContext.CancellationToken);
        await using var serving = start.Serving!;
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CancellationToken);

        var serve = serving.ServeAsync(StartTestSeams.Outputs(TextWriter.Null), stop.Token);
        await connection.Disposed.Task.WaitAsync(TestContext.CancellationToken);
        await stop.CancelAsync();
        await serve;

        Assert.AreEqual(answered, Encoding.ASCII.GetString(connection.WrittenBytes));
    }

    [TestMethod]
    public void ComposeExtendedProtocolServers_SwitchOnOrOff_RegistersOneServerForBothSchemesOnlyWhenOn()
    {
        var services = SurlServerComposition.ComposeUnservedExtendedServices(TimeProvider.System);

        var on = SurlServerComposition.ComposeExtendedProtocolServers(true, null, services);
        var off = SurlServerComposition.ComposeExtendedProtocolServers(false, null, services);

        var server = on.OfType<MemcachedServer>().Single();
        CollectionAssert.AreEqual(new[] { "memcached", "memcacheds" }, server.Schemes.ToArray());
        Assert.AreSame(services.ComposedServices.GetStore<MemcachedItems>(), ComposedServerFields.Single<MemcachedItems>(server));
        Assert.IsFalse(off.Any(composed => composed.Schemes.Contains("memcached") || composed.Schemes.Contains("memcacheds")));
    }

    [TestMethod]
    [DataRow(ListenUrl)]
    [DataRow("memcacheds://127.0.0.1:0")]
    public async Task RegisteredStores_AMemcachedListenUrlServed_HoldTheStoreAfterTheKeyspace(string listenUrl)
    {
        var start = await ComposeAsync("--self-signed", "redis://127.0.0.1:0", listenUrl);
        await using var serving = start.Serving!;

        var names = serving.Stores.RegisteredStoreOrder.Select(name => name.Text).ToList();

        Assert.AreEqual(names.IndexOf("keyspace") + 1, names.IndexOf("memcached"));
        Assert.IsNull(serving.Stores.RegisteredStores.Single(store => store.Name == MemcachedItems.StoreName).FolderName);
    }

    [TestMethod]
    public async Task RegisteredStores_NoMemcachedListenUrl_HoldNoMemcachedStore()
    {
        var start = await ComposeAsync("redis://127.0.0.1:0");
        await using var serving = start.Serving!;

        CollectionAssert.DoesNotContain(serving.Stores.RegisteredStoreOrder.ToArray(), MemcachedItems.StoreName);
    }

    [TestMethod]
    public void ComposeExtendedProtocolServers_ComposedTwice_BothServersShareTheOneSetOfItems()
    {
        var services = SurlServerComposition.ComposeUnservedExtendedServices(TimeProvider.System);

        var first = SurlServerComposition.ComposeExtendedProtocolServers(true, null, services).OfType<MemcachedServer>().Single();
        var second = SurlServerComposition.ComposeExtendedProtocolServers(true, null, services).OfType<MemcachedServer>().Single();

        Assert.AreSame(ComposedServerFields.Single<MemcachedItems>(first), ComposedServerFields.Single<MemcachedItems>(second));
    }

    private Task<SurlServerStart> ComposeAsync(params string[] args) =>
        SurlServerComposition.ComposeAsync(
            Parse(args), new StartTestSeams().Seams with { AreExtensionsTurnedOn = true }, TestContext.CancellationToken);
}
