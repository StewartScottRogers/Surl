using Surl.Api;
using Surl.McpServing;
using Surl.Protocol.Abstractions;

namespace Surl.Mcp;

// BL-2518: a store of a test's own (BL-2476) is named in surl-mcp's store filter and stores arguments like a built-in one.
[TestClass]
public sealed class CustomStoreNameTests
{
    private static readonly StoreName Calendar = new("calendar");

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public async Task GetEvents_StoreCalendar_ReturnsOnlyTheCalendarsChanges()
    {
        await using var host = await StartWithCalendarAsync();
        await Call(host.RunStoreOperation, """{"server_id": "s1", "store": "calendar", "operation": "add_event", "arguments": {"title": "standup"}}""");

        var calendar = await Call(host.GetEvents, """{"server_id": "s1", "store": "calendar"}""");

        Assert.IsFalse(calendar.IsError);
        var events = calendar.StructuredContent!.Value.GetProperty("events").EnumerateArray().ToList();
        Assert.IsNotEmpty(events);
        Assert.IsTrue(events.All(change => change.GetProperty("store").GetString() == "calendar"));
    }

    [TestMethod]
    public async Task WaitForEvent_StoreCalendar_ReturnsTheCalendarsChange()
    {
        await using var host = await StartWithCalendarAsync();
        await Call(host.RunStoreOperation, """{"server_id": "s1", "store": "calendar", "operation": "add_event", "arguments": {"title": "standup"}}""");

        var waited = await Call(host.WaitForEvent, """{"server_id": "s1", "store": "calendar", "timeout_ms": 30000}""");

        Assert.IsFalse(waited.IsError);
        Assert.AreEqual("calendar", waited.StructuredContent!.Value.GetProperty("event").GetProperty("store").GetString());
    }

    [TestMethod]
    public async Task ResetServer_StoresCalendar_EmptiesTheCalendar()
    {
        await using var host = await StartWithCalendarAsync();
        await Call(host.RunStoreOperation, """{"server_id": "s1", "store": "calendar", "operation": "add_event", "arguments": {"title": "standup"}}""");

        var reset = await Call(host.ResetServer, """{"server_id": "s1", "stores": ["calendar"]}""");
        var listed = await Call(host.RunStoreOperation, """{"server_id": "s1", "store": "calendar", "operation": "list_events"}""");

        Assert.IsFalse(reset.IsError);
        Assert.AreEqual(0, listed.StructuredContent!.Value.GetProperty("result").GetProperty("events").GetArrayLength());
    }

    [TestMethod]
    public async Task SnapshotAndRestoreServer_StoresCalendar_PutTheCalendarBack()
    {
        await using var host = await StartWithCalendarAsync();
        await Call(host.RunStoreOperation, """{"server_id": "s1", "store": "calendar", "operation": "add_event", "arguments": {"title": "standup"}}""");
        var snapshot = await Call(host.SnapshotServer, """{"server_id": "s1", "stores": ["calendar"]}""");
        await Call(host.ResetServer, """{"server_id": "s1", "stores": ["calendar"]}""");

        var restore = await Call(host.RestoreServer, """{"server_id": "s1", "snapshot_id": "p1", "stores": ["calendar"]}""");
        var listed = await Call(host.RunStoreOperation, """{"server_id": "s1", "store": "calendar", "operation": "list_events"}""");

        Assert.IsFalse(snapshot.IsError);
        Assert.IsFalse(restore.IsError);
        Assert.AreEqual(1, listed.StructuredContent!.Value.GetProperty("result").GetProperty("events").GetArrayLength());
    }

    [TestMethod]
    [DataRow("get_events", "store")]
    [DataRow("wait_for_event", "store")]
    public async Task EventTools_AStoreNoServerStoreHolds_IsAnErrorNamingIt(string tool, string argument)
    {
        await using var host = await StartWithCalendarAsync();
        var target = tool == "get_events" ? host.GetEvents : host.WaitForEvent;

        var result = await Call(target, $$"""{"server_id": "s1", "{{argument}}": "ticket_queue"}""");

        Assert.IsTrue(result.IsError);
        Assert.AreEqual("the server holds no store named 'ticket_queue'", Assert.ContainsSingle(result.TextContent));
    }

    [TestMethod]
    [DataRow("Bad-Name")]
    [DataRow("double__underscore")]
    public async Task EventToolsAndStoreSetTools_AMalformedName_AreRefusedWithTheInvalidNameText(string name)
    {
        await using var host = await StartWithCalendarAsync();
        await Call(host.SnapshotServer, """{"server_id": "s1", "stores": ["calendar"]}""");

        var events = await Call(host.GetEvents, $$"""{"server_id": "s1", "store": "{{name}}"}""");
        var reset = await Call(host.ResetServer, $$"""{"server_id": "s1", "stores": ["{{name}}"]}""");
        var snapshot = await Call(host.SnapshotServer, $$"""{"server_id": "s1", "stores": ["{{name}}"]}""");
        var restore = await Call(host.RestoreServer, $$"""{"server_id": "s1", "snapshot_id": "p1", "stores": ["{{name}}"]}""");

        Assert.AreEqual("store must be a lower-case name of letters, digits and single underscores", Assert.ContainsSingle(events.TextContent));
        foreach (var result in new[] { reset, snapshot, restore })
        {
            Assert.IsTrue(result.IsError);
            Assert.AreEqual("stores must be a lower-case name of letters, digits and single underscores", Assert.ContainsSingle(result.TextContent));
        }
    }

    [TestMethod]
    public async Task ResetServer_AStoreNoServerStoreHolds_IsAnErrorNamingIt()
    {
        await using var host = await StartWithCalendarAsync();

        var result = await Call(host.ResetServer, """{"server_id": "s1", "stores": ["ticket_queue"]}""");

        Assert.IsTrue(result.IsError);
        StringAssert.Contains(Assert.ContainsSingle(result.TextContent), "ticket_queue");
    }

    private async Task<McpTestHost> StartWithCalendarAsync()
    {
        var host = new McpTestHost(configureOptions: options =>
            options.Stores.Add(new SurlStoreRegistration(Calendar, services => new CalendarStore(Calendar) { Events = services.Events })));
        var started = await Call(host.StartServer, """{"listen_urls": ["http://127.0.0.1:0"]}""");
        Assert.IsFalse(started.IsError, started.TextContent.FirstOrDefault());
        return host;
    }

    private Task<McpToolResult> Call(McpTool tool, string arguments) =>
        McpTestHost.CallAsync(tool, arguments, TestContext.CancellationToken);
}
