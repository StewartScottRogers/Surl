using Surl.Api;
using Surl.Protocol.Abstractions;

namespace Surl.Mcp;

// BL-2529: stop_server tells an agent why a stop was not clean, and a stop is finished before the server is forgotten.
[TestClass]
public sealed class StopServerToolFailureTests
{
    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public async Task Handler_ServingCrashed_IsAnErrorWithTheFailureText()
    {
        await using var host = new McpTestHost(listenerFactory: new FakeListenerFactory { AcceptFailure = new InvalidOperationException("accept broke") });
        await McpTestHost.CallAsync(host.StartServer, """{"listen_urls": ["http://127.0.0.1:0"]}""", TestContext.CancellationToken);

        var result = await McpTestHost.CallAsync(host.StopServer, """{"server_id": "s1"}""", TestContext.CancellationToken);

        Assert.IsTrue(result.IsError);
        Assert.AreEqual("(125) Internal error: accept broke", Assert.ContainsSingle(result.TextContent));
        Assert.IsEmpty(host.Servers.List());
    }

    [TestMethod]
    public async Task Handler_AStoreCannotBeSaved_IsAnErrorWithTheFailureText()
    {
        await using var host = new McpTestHost(configureOptions: options =>
        {
            options.DataDirectory = "served";
            options.Stores.Add(new SurlStoreRegistration(
                new StoreName("calendar"), _ => new CalendarStore { SaveFailure = new IOException("disk full") }));
        });
        await McpTestHost.CallAsync(host.StartServer, """{"listen_urls": ["http://127.0.0.1:0"]}""", TestContext.CancellationToken);

        var result = await McpTestHost.CallAsync(host.StopServer, """{"server_id": "s1"}""", TestContext.CancellationToken);

        Assert.IsTrue(result.IsError);
        var text = Assert.ContainsSingle(result.TextContent);
        StringAssert.StartsWith(text, "(23) Could not write ");
        StringAssert.EndsWith(text, ": disk full");
    }

    [TestMethod]
    public async Task StopAsync_CancelledBeforeItBegins_KeepsTheServerListedAndRunning()
    {
        await using var host = new McpTestHost();
        await McpTestHost.CallAsync(host.StartServer, """{"listen_urls": ["http://127.0.0.1:0"]}""", TestContext.CancellationToken);

        await Assert.ThrowsExactlyAsync<OperationCanceledException>(
            () => host.Servers.StopAsync("s1", new CancellationToken(canceled: true)));

        Assert.AreEqual("s1", Assert.ContainsSingle(host.Servers.List()).ServerId);
        Assert.AreEqual(1, host.Seams.ListenerFactory.OpenListenerCount);
    }
}
