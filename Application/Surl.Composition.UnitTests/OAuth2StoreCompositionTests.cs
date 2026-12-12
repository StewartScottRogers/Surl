using Surl.Cli;
using Surl.Protocol.Abstractions;

namespace Surl.Composition;

/// <summary>
/// The <c>oauth2</c> store is held only by an instance that serves HTTP with a provider (ADR-0211, BL-2628), and a reset
/// goes back to the clients the options gave.
/// </summary>
[TestClass]
public sealed class OAuth2StoreCompositionTests
{
    private static readonly StoreName OAuth2 = new("oauth2");

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public async Task DescribeStores_HttpWithAnOAuth2Client_HoldsTheOAuth2Store()
    {
        await using var running = await ComposeAsync("--oauth2-client", "app:s3cret", "--oauth2-allow-http", "http://127.0.0.1:0/");

        Assert.IsTrue(running.Stores.DescribeStores().Any(store => store.Store == OAuth2));
    }

    [TestMethod]
    public async Task DescribeStores_HttpWithNoOAuth2Client_HoldsNoOAuth2Store()
    {
        await using var running = await ComposeAsync("http://127.0.0.1:0/");

        Assert.IsFalse(running.Stores.DescribeStores().Any(store => store.Store == OAuth2));
    }

    [TestMethod]
    public async Task DescribeStores_AnOAuth2ClientButNoHttpListener_HoldsNoOAuth2Store()
    {
        await using var running = await ComposeAsync("--oauth2-client", "app:s3cret", "pop3://127.0.0.1:0/");

        Assert.IsFalse(running.Stores.DescribeStores().Any(store => store.Store == OAuth2));
    }

    [TestMethod]
    public async Task ResetAsync_AfterAddingAClient_KeepsOnlyTheClientTheOptionGave()
    {
        await using var running = await ComposeAsync("--oauth2-client", "app:s3cret", "--oauth2-allow-http", "http://127.0.0.1:0/");
        await running.Stores.RunOperationAsync(
            OAuth2,
            "add_client",
            new Dictionary<string, StoreArgumentValue> { ["id"] = StoreArgumentValue.Text("extra"), ["secret"] = StoreArgumentValue.Text("x") },
            new IdWriter(),
            TestContext.CancellationToken);

        await running.Stores.ResetAsync(OAuth2, TestContext.CancellationToken);
        var writer = new IdWriter();
        await running.Stores.RunOperationAsync(OAuth2, "list_clients", new Dictionary<string, StoreArgumentValue>(), writer, TestContext.CancellationToken);

        CollectionAssert.AreEqual(new[] { "app" }, writer.Ids.ToArray());
    }

    private async Task<ComposedServing> ComposeAsync(params string[] arguments)
    {
        var start = await SurlServerComposition.ComposeAsync(
            CommandLineParser.Parse(["--allow-anonymous", .. arguments], []).CommandLine!,
            new StartTestSeams().Seams,
            TestContext.CancellationToken);
        Assert.IsNull(start.Failure);
        return start.Serving!;
    }

    private sealed class IdWriter : IStoreResultWriter
    {
        public List<string> Ids { get; } = [];

        public void Text(string name, string? value)
        {
            if (name == "id")
            {
                Ids.Add(value!);
            }
        }

        public void Number(string name, long value)
        {
        }

        public void Flag(string name, bool value)
        {
        }

        public void Bytes(string name, ReadOnlyMemory<byte> value)
        {
        }

        public void BeginList(string name)
        {
        }

        public void BeginItem()
        {
        }

        public void EndItem()
        {
        }

        public void EndList()
        {
        }
    }
}
