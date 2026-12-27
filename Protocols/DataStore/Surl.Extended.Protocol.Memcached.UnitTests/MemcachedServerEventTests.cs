using System.Globalization;
using Surl.Protocol.Abstractions;

namespace Surl.Extended.Protocol.Memcached;

/// <summary>The changes <see cref="MemcachedServer"/>'s commands publish, each naming their exchange (ADR-0234 decision 8).</summary>
[TestClass]
public sealed class MemcachedServerEventTests
{
    private readonly MemcachedTestServer server = new();

    [TestMethod]
    public async Task EveryCommandThatChangesAnItem_PublishesItNamingTheExchange()
    {
        await SendAsync(
            "set k 0 0 1\r\n1\r\nadd a 0 0 1\r\n2\r\nreplace a 0 0 1\r\n3\r\nappend a 0 0 1\r\n4\r\n"
            + "prepend a 0 0 1\r\n5\r\ncas a 0 0 1 5\r\n6\r\nincr a 1\r\ndecr a 1\r\ntouch k 60\r\ngat 90 k a\r\n"
            + "delete k\r\nflush_all\r\n");

        AssertPublished(
            "written k 7", "written a 7", "written a 7", "written a 7", "written a 7", "written a 7",
            "written a 7", "written a 7", "written k 7", "written k 7", "written a 7", "deleted k 7", "deleted  7");
    }

    [TestMethod]
    public async Task CommandsThatChangeNothing_PublishNothing()
    {
        await SendAsync(
            "get k\r\ngets k\r\ngat 60 k\r\ndelete k\r\nincr k 1\r\ntouch k 1\r\nflush_all\r\nflush_all 60\r\n"
            + "replace k 0 0 1\r\n1\r\ncas k 0 0 1 1\r\n1\r\nversion\r\nstats\r\nverbosity 1\r\n");

        AssertPublished();
    }

    [TestMethod]
    public async Task Gat_NamingAKeyTwice_PublishesItOnceAndAnswersItTwice()
    {
        await SendAsync("set k 0 0 1\r\nv\r\n");
        server.Clock.StepPerRead = TimeSpan.FromSeconds(1);

        var reply = await SendAsync("gat 60 k k\r\n");

        Assert.AreEqual("VALUE k 0 1\r\nv\r\nVALUE k 0 1\r\nv\r\nEND\r\n", reply);
        AssertPublished("written k 7", "written k 7");
    }

    [TestMethod]
    public async Task Set_OfAValueTooLarge_PublishesTheDroppedOlderItem()
    {
        await SendAsync("set k 0 0 1\r\nv\r\nset k 0 0 1048577 noreply\r\n" + new string('x', 1048577) + "\r\n");

        AssertPublished("written k 7", "deleted k 7");
    }

    [TestMethod]
    public async Task Stats_FindingAnExpiredItem_PublishesItsRemoval()
    {
        await SendAsync("set k 0 1 1\r\nv\r\n");
        server.Clock.Advance(TimeSpan.FromSeconds(1));

        var reply = await SendAsync("stats\r\n");

        Assert.Contains("STAT curr_items 0\r\n", reply);
        Assert.Contains("STAT bytes 0\r\n", reply);
        AssertPublished("written k 7", "deleted k 7");
    }

    public TestContext TestContext { get; set; } = null!;

    private Task<string> SendAsync(string inbound) => server.SendAsync(inbound, TestContext.CancellationToken);

    private void AssertPublished(params string[] expected) =>
        CollectionAssert.AreEqual(
            expected,
            server.Events.Events.OfType<StoreChangedEvent>()
                .Select(change => string.Create(CultureInfo.InvariantCulture, $"{change.Change} {change.Name} {change.ExchangeId}"))
                .ToArray());
}
