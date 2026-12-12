using System.Text;
using System.Text.RegularExpressions;
using Surl.Cli;
using Surl.Core;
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

    [TestMethod]
    public async Task DescribeStores_OnlyTheOpenIdConnectLevel_ListsTheDeviceOperations()
    {
        await using var openId = await ComposeAsync("--oauth2-public-client", "pub", "--oauth2-allow-http", "http://127.0.0.1:0/");
        await using var clientCredentials = await ComposeAsync("--oauth2-client", "app:s3cret", "--oauth2-allow-http", "http://127.0.0.1:0/");

        var withDevices = openId.Stores.DescribeStores().Single(store => store.Store == OAuth2).Operations.Select(operation => operation.Name).ToArray();
        var without = clientCredentials.Stores.DescribeStores().Single(store => store.Store == OAuth2).Operations.Select(operation => operation.Name).ToArray();

        CollectionAssert.IsSubsetOf(new[] { "list_device_codes", "approve_device", "deny_device" }, withDevices);
        Assert.DoesNotContain("approve_device", without);
        Assert.DoesNotContain("deny_device", without);
        Assert.DoesNotContain("list_device_codes", without);
    }

    [TestMethod]
    public async Task RunOperationAsync_ApproveDeviceOfACodeTheEndpointIssued_PublishesOneEventNamedByTheUserCode()
    {
        var connection = new FakeConnection(
            Encoding.ASCII.GetBytes(
                "POST /oauth2/device HTTP/1.1\r\nHost: x\r\nContent-Type: application/x-www-form-urlencoded\r\nContent-Length: 13\r\nConnection: close\r\n\r\nclient_id=pub"));
        var seams = new StartTestSeams(new FakeListenerFactory
        {
            ConnectionsByScheme = new Dictionary<string, Task<FakeConnection>> { ["http"] = Task.FromResult(connection) },
        });
        var start = await SurlServerComposition.ComposeAsync(
            StartTestSeams.Parse("--oauth2-public-client", "pub", "--oauth2-allow-http", "--allow-anonymous", "http://127.0.0.1:0/"),
            seams.Seams,
            TestContext.CancellationToken);
        await using var serving = start.Serving!;
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CancellationToken);
        var serve = serving.ServeAsync(StartTestSeams.Outputs(TextWriter.Null), stop.Token);
        await connection.Disposed.Task.WaitAsync(TestContext.CancellationToken);
        var userCode = Regex.Match(Encoding.ASCII.GetString(connection.WrittenBytes), "\"user_code\":\"([^\"]+)\"").Groups[1].Value;
        await using var subscription = serving.Events.Subscribe(new SurlEventSubscriptionOptions());

        await serving.Stores.RunOperationAsync(
            OAuth2,
            "approve_device",
            new Dictionary<string, StoreArgumentValue> { ["user_code"] = StoreArgumentValue.Text(userCode) },
            new IdWriter(),
            TestContext.CancellationToken);
        List<StoreChangedEvent> changes = [];
        while (subscription.TryRead(out var published))
        {
            if (published is StoreChangedEvent change && change.Store == OAuth2)
            {
                changes.Add(change);
            }
        }

        await stop.CancelAsync();
        await serve;
        Assert.AreNotEqual(string.Empty, userCode);
        Assert.HasCount(1, changes);
        Assert.AreEqual($"device/{userCode}", changes[0].Name);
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
