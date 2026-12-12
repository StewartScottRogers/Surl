using Surl.Cli;
using Surl.Protocol.Abstractions;

namespace Surl.Composition;

/// <summary>
/// The <c>webdav</c> store is held only by an instance given <c>--webdav</c> (ADR-0213 decision 6, BL-2786) and is seeded by
/// <c>--seed webdav:set_property</c>.
/// </summary>
[TestClass]
public sealed class WebDavStoreCompositionTests
{
    private static readonly StoreName WebDav = new("webdav");

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public async Task DescribeStores_WithWebDav_HoldsTheWebDavStoreAfterContent()
    {
        await using var running = await ComposeAsync("--webdav", "http://127.0.0.1:0/");

        var order = running.Stores.RegisteredStoreOrder.ToList();

        Assert.IsTrue(running.Stores.DescribeStores().Any(store => store.Store == WebDav));
        Assert.IsTrue(order.IndexOf(WebDav) > order.IndexOf(StoreName.Content));
    }

    [TestMethod]
    public async Task DescribeStores_WithoutWebDav_HoldsNoWebDavStore()
    {
        await using var running = await ComposeAsync("http://127.0.0.1:0/");

        Assert.IsFalse(running.Stores.DescribeStores().Any(store => store.Store == WebDav));
    }

    [TestMethod]
    public async Task Start_SeedingAPropertyThroughTheCommandLine_HoldsItUntilAReset()
    {
        await using var running = await ComposeAsync(
            "--webdav", "--seed", "webdav:set_property;path=/a.txt;namespace=urn:t;name=tag;value=x", "http://127.0.0.1:0/");

        var seeded = await ListValuesAsync(running);
        await running.Stores.ResetAsync(WebDav, TestContext.CancellationToken);
        var afterReset = await ListValuesAsync(running);

        CollectionAssert.AreEqual(new[] { "x" }, seeded);
        Assert.IsEmpty(afterReset);
    }

    private async Task<string[]> ListValuesAsync(ComposedServing running)
    {
        var writer = new ValueWriter();
        await running.Stores.RunOperationAsync(
            WebDav,
            "list_properties",
            new Dictionary<string, StoreArgumentValue> { ["path"] = StoreArgumentValue.Text("/a.txt") },
            writer,
            TestContext.CancellationToken);
        return [.. writer.Values];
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

    private sealed class ValueWriter : IStoreResultWriter
    {
        public List<string> Values { get; } = [];

        public void Text(string name, string? value)
        {
            if (name == "value")
            {
                Values.Add(value!);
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
