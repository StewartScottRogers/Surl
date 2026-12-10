using System.Text.Json;
using Surl.Api;
using Surl.Protocol.Abstractions;

namespace Surl.Mcp;

// BL-1202: get_events and wait_for_event filter by store and by a store change's name, as Surl.Api's SurlEventQuery does.
[TestClass]
public sealed class StoreEventFilterTests
{
    private const string StartMailAndFiles =
        """{"listen_urls": ["pop3://127.0.0.1:0"], "arguments": ["--user", "alice:secret", "--allow-plaintext-auth"]}""";

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public async Task GetEvents_StoreContent_ReturnsOnlyTheFilesChange()
    {
        await using var host = await SeededHostAsync();

        var all = await McpTestHost.CallAsync(
            host.GetEvents, """{"server_id": "s1", "kinds": ["store_changed"]}""", TestContext.CancellationToken);
        var content = await McpTestHost.CallAsync(
            host.GetEvents, """{"server_id": "s1", "store": "content"}""", TestContext.CancellationToken);

        Assert.IsGreaterThan(1, all.StructuredContent!.Value.GetProperty("events").GetArrayLength());
        var change = Assert.ContainsSingle(content.StructuredContent!.Value.GetProperty("events").EnumerateArray());
        Assert.AreEqual("content", change.GetProperty("store").GetString());
        Assert.AreEqual("/seeded.txt", change.GetProperty("name").GetString());
    }

    [TestMethod]
    public async Task WaitForEvent_NameOfOneSeededPath_ReturnsThatChange()
    {
        await using var host = await SeededHostAsync();

        var result = await McpTestHost.CallAsync(
            host.WaitForEvent, """{"server_id": "s1", "name": "/seeded.txt", "timeout_ms": 30000}""", TestContext.CancellationToken);

        Assert.IsFalse(result.IsError);
        Assert.AreEqual("/seeded.txt", result.StructuredContent!.Value.GetProperty("event").GetProperty("name").GetString());
    }

    [TestMethod]
    public async Task WaitForEvent_NameNothingTouched_TimesOut()
    {
        var clock = new ManualTimeProvider();
        await using var host = await SeededHostAsync(clock);

        var waiting = McpTestHost.CallAsync(
            host.WaitForEvent, """{"server_id": "s1", "name": "/untouched", "timeout_ms": 1500}""", TestContext.CancellationToken);
        await clock.WaitForTimerAsync(TimeSpan.FromMilliseconds(1500), TestContext.CancellationToken);
        clock.Advance(TimeSpan.FromMilliseconds(1500));
        var result = await waiting;

        Assert.IsFalse(result.IsError);
        Assert.AreEqual("""{"timed_out":true}""", Assert.ContainsSingle(result.TextContent));
    }

    [TestMethod]
    public async Task GetEvents_StoreMailAndChangeSeeded_ReturnsExactlyTheSeededEvents()
    {
        await using var host = await SeededHostAsync();

        var result = await McpTestHost.CallAsync(
            host.GetEvents, """{"server_id": "s1", "store": "mail", "change": "seeded"}""", TestContext.CancellationToken);

        var events = result.StructuredContent!.Value.GetProperty("events").EnumerateArray().ToList();
        Assert.IsNotEmpty(events);
        foreach (var change in events)
        {
            Assert.AreEqual("mail", change.GetProperty("store").GetString());
            Assert.AreEqual("seeded", change.GetProperty("change").GetString());
        }
    }

    [TestMethod]
    public async Task GetEvents_ValidChangeNoEventCarries_ReturnsNone()
    {
        await using var host = await SeededHostAsync();

        var result = await McpTestHost.CallAsync(
            host.GetEvents, """{"server_id": "s1", "change": "never_happened"}""", TestContext.CancellationToken);

        Assert.IsFalse(result.IsError);
        Assert.AreEqual(0, result.StructuredContent!.Value.GetProperty("events").GetArrayLength());
    }

    [TestMethod]
    public async Task WaitForEvent_Change_ReturnsTheFirstMatchingEvent()
    {
        await using var host = await SeededHostAsync();

        var result = await McpTestHost.CallAsync(
            host.WaitForEvent, """{"server_id": "s1", "change": "seeded", "timeout_ms": 30000}""", TestContext.CancellationToken);

        Assert.IsFalse(result.IsError);
        Assert.AreEqual("seeded", result.StructuredContent!.Value.GetProperty("event").GetProperty("change").GetString());
    }

    [TestMethod]
    public async Task GetEventsAndWaitForEvent_InvalidChange_AreRefusedWithAdr200Text()
    {
        await using var host = await SeededHostAsync();

        var got = await McpTestHost.CallAsync(
            host.GetEvents, """{"server_id": "s1", "change": "Bad-Name"}""", TestContext.CancellationToken);
        var waited = await McpTestHost.CallAsync(
            host.WaitForEvent, """{"server_id": "s1", "change": "double__underscore"}""", TestContext.CancellationToken);

        Assert.IsTrue(got.IsError);
        Assert.IsTrue(waited.IsError);
        Assert.AreEqual(
            "change must be a lower-case name of letters, digits and single underscores", Assert.ContainsSingle(got.TextContent));
        Assert.AreEqual(
            "change must be a lower-case name of letters, digits and single underscores", Assert.ContainsSingle(waited.TextContent));
    }

    [TestMethod]
    public void Matches_ChangeGiven_OnlyAStoreChangeOfThatChangeMatches()
    {
        var filter = new EventToolFilter(new SurlEventQuery(), null, StoreChangeName.Seeded);

        Assert.IsTrue(filter.Matches(new StoreChangedEvent(StoreKind.Mail, StoreChange.Seeded, "INBOX", null, null)));
        Assert.IsFalse(filter.Matches(new StoreChangedEvent(StoreKind.Mail, StoreChange.Written, "INBOX", null, null)));
        Assert.IsFalse(filter.Matches(new HookFailedEvent("h", HookFailure.Threw, "m")));
    }

    [TestMethod]
    public void Schema_StoreEnum_ListsEveryWellKnownStoreName()
    {
        using var schema = JsonDocument.Parse(GetEventsTool.InputSchema);
        var listed = schema.RootElement.GetProperty("properties").GetProperty("store").GetProperty("enum")
            .EnumerateArray().Select(item => item.GetString()).ToArray();

        CollectionAssert.AreEqual(
            StoreName.WellKnown.Select(name => name.Text).ToArray(), listed);
    }

    private async Task<McpTestHost> SeededHostAsync(TimeProvider? clock = null)
    {
        var host = new McpTestHost(timeProvider: clock);
        var started = await McpTestHost.CallAsync(host.StartServer, StartMailAndFiles, TestContext.CancellationToken);
        Assert.IsFalse(started.IsError, string.Join(Environment.NewLine, started.TextContent));
        var mail = await McpTestHost.CallAsync(
            host.SeedMail, """{"server_id": "s1", "to": "alice@x", "message": "Subject: hi\r\n\r\nhello\r\n"}""", TestContext.CancellationToken);
        Assert.IsFalse(mail.IsError, string.Join(Environment.NewLine, mail.TextContent));
        var file = await McpTestHost.CallAsync(
            host.PutFile, """{"server_id": "s1", "path": "/seeded.txt", "text": "x"}""", TestContext.CancellationToken);
        Assert.IsFalse(file.IsError, string.Join(Environment.NewLine, file.TextContent));
        return host;
    }
}
