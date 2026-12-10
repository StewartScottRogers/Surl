using Surl.Protocol.Abstractions;
using static Surl.Control.ControlHarness;

namespace Surl.Control;

[TestClass]
public sealed class ControlCustomStoreNamesTests
{
    public TestContext TestContext { get; set; } = null!;

    private static FakeControlTarget TargetHoldingCalendar()
    {
        var target = new FakeControlTarget();
        target.HeldStoreNames.Add(new StoreName("calendar"));

        return target;
    }

    [TestMethod]
    public async Task StoreSelection_NameOfACustomStoreTheTargetHolds_IsPassedToTheTarget()
    {
        var target = TargetHoldingCalendar();

        var response = await ServeAsync(Endpoint(target), Request("POST", "/v1/reset?stores=calendar,mail"), new ManualTimeProvider(), TestContext.CancellationToken);

        Assert.AreEqual("HTTP/1.1 204 No Content", StatusLine(response));
        CollectionAssert.AreEqual(new[] { "Reset [Calendar Mail]" }, target.Calls);
    }

    [TestMethod]
    public async Task StoreSelection_UnknownName_ListsTheCustomStoreAmongTheAllowedNames()
    {
        var response = await ServeAsync(Endpoint(TargetHoldingCalendar()), Request("POST", "/v1/reset?stores=nope"), new ManualTimeProvider(), TestContext.CancellationToken);

        Assert.AreEqual("HTTP/1.1 400 Bad Request", StatusLine(response));
        Assert.AreEqual(
            "{\"error\":\"bad_request\",\"message\":\"query key stores must name one or more of accounts, bus, calendar, content, directory, exchanges, keyspace, mail, producers, proxy_accounts, sessions, tls_srp_accounts, uploads, zones, separated by commas\"}",
            Body(response));
    }

    [TestMethod]
    public async Task FindEventsAsync_StoreNameOfACustomStoreTheTargetHolds_Is200()
    {
        var response = await ServeAsync(Endpoint(TargetHoldingCalendar()), Request("GET", "/v1/events?store=calendar"), new ManualTimeProvider(), TestContext.CancellationToken);

        Assert.AreEqual("HTTP/1.1 200 OK", StatusLine(response));
    }

    [TestMethod]
    public async Task FindEventsAsync_UnknownStore_ListsTheCustomStoreAmongTheAllowedNames()
    {
        var response = await ServeAsync(Endpoint(TargetHoldingCalendar()), Request("GET", "/v1/events?store=nope"), new ManualTimeProvider(), TestContext.CancellationToken);

        StringAssert.Contains(Body(response), "query key store must be one of accounts, bus, calendar, content,");
    }

    [TestMethod]
    public async Task StoreSelection_TargetWithoutItsOwnStoreNames_AcceptsTheBuiltInStores()
    {
        var inner = new FakeControlTarget();

        var response = await ServeAsync(Endpoint(new TargetWrittenBeforeDeliveredToControlTarget(inner)), Request("POST", "/v1/reset?stores=zones"), new ManualTimeProvider(), TestContext.CancellationToken);

        Assert.AreEqual("HTTP/1.1 204 No Content", StatusLine(response));
        CollectionAssert.AreEqual(new[] { "Reset [Zones]" }, inner.Calls);
    }

    private static FakeControlTarget TargetHoldingOnlyContent()
    {
        var target = new FakeControlTarget();
        target.HeldStoreNames.Clear();
        target.HeldStoreNames.Add(StoreName.Content);

        return target;
    }

    [TestMethod]
    [DataRow("/v1/reset?stores=directory")]
    [DataRow("/v1/snapshots?stores=directory")]
    [DataRow("/v1/snapshots/p1/restore?stores=directory")]
    public async Task StoreSelection_WellKnownStoreTheInstanceDoesNotHold_Is409WithTheTargetsText(string requestTarget)
    {
        var endpoint = Endpoint(TargetHoldingOnlyContent());
        await ServeAsync(endpoint, Request("POST", "/v1/snapshots"), new ManualTimeProvider(), TestContext.CancellationToken);

        var response = await ServeAsync(endpoint, Request("POST", requestTarget), new ManualTimeProvider(), TestContext.CancellationToken);

        Assert.AreEqual("HTTP/1.1 409 Conflict", StatusLine(response));
        Assert.AreEqual("{\"error\":\"conflict\",\"message\":\"Directory: This instance does not hold this store.\"}", Body(response));
    }

    [TestMethod]
    public async Task FindEventsAsync_WellKnownStoreTheInstanceDoesNotHold_Is200AndEmpty()
    {
        var response = await ServeAsync(Endpoint(TargetHoldingOnlyContent()), Request("GET", "/v1/events?store=keyspace"), new ManualTimeProvider(), TestContext.CancellationToken);

        Assert.AreEqual("HTTP/1.1 200 OK", StatusLine(response));
        StringAssert.Contains(Body(response), "\"events\":[]");
    }

    [TestMethod]
    public async Task StoreSelection_NameThatIsNeitherWellKnownNorHeld_Is400()
    {
        var response = await ServeAsync(Endpoint(TargetHoldingOnlyContent()), Request("POST", "/v1/reset?stores=nope"), new ManualTimeProvider(), TestContext.CancellationToken);

        Assert.AreEqual("HTTP/1.1 400 Bad Request", StatusLine(response));
    }
}

