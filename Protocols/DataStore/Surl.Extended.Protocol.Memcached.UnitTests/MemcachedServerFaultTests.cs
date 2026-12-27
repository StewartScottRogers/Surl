using Surl.Protocol.Abstractions;

namespace Surl.Extended.Protocol.Memcached;

/// <summary>Each fault of ADR-0234 decision 9.</summary>
[TestClass]
public sealed class MemcachedServerFaultTests
{
    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public async Task ErrorRule_AnswersAServerErrorInPlaceOfRunningTheCommand()
    {
        var server = new MemcachedTestServer
        {
            Faults = new ScriptedFaultPlan(new FaultRule("e", FaultKind.Error) { Command = "SET", Reply = "try later" }),
        };

        var written = await server.SendAsync(
            "set k 0 0 1\r\nx\r\nset k 0 0 1 noreply\r\nx\r\nget k\r\n", TestContext.CancellationToken);

        Assert.AreEqual("SERVER_ERROR try later\r\nEND\r\n", written);
        var applied = server.Events.Events.OfType<FaultAppliedEvent>().ToArray();
        Assert.HasCount(2, applied);
        Assert.AreEqual("k", applied[0].Target);
    }

    [TestMethod]
    [DataRow(null)]
    [DataRow("")]
    [DataRow("two\r\nlines")]
    public async Task ErrorRuleWhoseReplyDoesNotFitOneLine_IsNotAppliedAndTheCommandRuns(string? reply)
    {
        var server = new MemcachedTestServer
        {
            Faults = new ScriptedFaultPlan(new FaultRule("e", FaultKind.Error) { Stage = FaultStage.Command, Reply = reply }),
        };

        Assert.AreEqual("VERSION 1.6.39\r\n", await server.SendAsync("version\r\n", TestContext.CancellationToken));
        Assert.Contains("Fault rule e not applied to VERSION: its reply does not fit a SERVER_ERROR line.", server.Log.Notes);
    }

    [TestMethod]
    [DataRow("set k 0 0 1\r\n9\r\n")]
    [DataRow("add k 0 0 1\r\n9\r\n")]
    [DataRow("cas k 0 0 1 99\r\n9\r\n")]
    [DataRow("append k 0 0 1\r\n9\r\n")]
    [DataRow("incr k 1\r\n")]
    [DataRow("decr k 1\r\n")]
    public async Task OutOfSpaceRule_RefusesTheWriteAndChangesNothing(string request)
    {
        var server = new MemcachedTestServer
        {
            Faults = new ScriptedFaultPlan(new FaultRule("o", FaultKind.OutOfSpace) { Stage = FaultStage.StoreWrite }),
        };
        server.Items.Set("k"u8, 0, 0, "5"u8);

        var written = await server.SendAsync(request + "get k\r\n", TestContext.CancellationToken);

        Assert.AreEqual("SERVER_ERROR out of memory storing object\r\nVALUE k 0 1\r\n5\r\nEND\r\n", written);
        Assert.AreEqual(FaultStage.StoreWrite, server.Events.Events.OfType<FaultAppliedEvent>().Single().Stage);
    }

    [TestMethod]
    public async Task DropRule_AbortsTheConnectionUnanswered()
    {
        var server = new MemcachedTestServer
        {
            Faults = new ScriptedFaultPlan(new FaultRule("d", FaultKind.Drop) { Command = "FLUSH_ALL" }),
        };
        server.Items.Set("k"u8, 0, 0, "5"u8);
        var connection = MemcachedTestServer.Connection("flush_all\r\nversion\r\n");

        await server.Server.ServeAsync(connection, server.Context(TestContext.CancellationToken));

        Assert.IsTrue(connection.Aborted);
        Assert.AreEqual(string.Empty, MemcachedTestServer.Written(connection));
        Assert.AreEqual(1, server.Items.ItemCount);
    }

    [TestMethod]
    public async Task DelayRule_HoldsTheAnswerOnTheClock()
    {
        var idleClock = new RecordingIdleClock();
        var server = new MemcachedTestServer
        {
            Faults = new ScriptedFaultPlan(new FaultRule("s", FaultKind.Delay) { Command = "VERSION", DelayMilliseconds = 60000 }),
            IdleClock = idleClock,
        };
        var connection = MemcachedTestServer.Connection("version\r\n", peerHalfCloses: false);
        using var exchange = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CancellationToken);
        var serving = server.Server.ServeAsync(connection, server.Context(exchange.Token));

        await idleClock.FirstPause;
        Assert.AreEqual(string.Empty, MemcachedTestServer.Written(connection));
        server.Clock.Advance(TimeSpan.FromMinutes(1));

        while (MemcachedTestServer.Written(connection).Length == 0 && !serving.IsCompleted)
        {
            await Task.Yield();
        }

        Assert.AreEqual("VERSION 1.6.39\r\n", MemcachedTestServer.Written(connection));
        await exchange.CancelAsync();
        await Assert.ThrowsAsync<OperationCanceledException>(() => serving);
    }

    [TestMethod]
    public async Task FaultPoint_NamesTheExchangeSchemeAccountKeyAndCommand()
    {
        var plan = new ScriptedFaultPlan();
        var server = new MemcachedTestServer(anonymous: false) { Faults = plan };

        await server.SendAsync(
            "set auth 0 0 12\r\nalice s3cret\r\nset k 0 0 1\r\nx\r\nflush_all\r\n", TestContext.CancellationToken);

        var points = plan.Points;
        CollectionAssert.AreEqual(
            new[] { "SET", "SET", "FLUSH_ALL" }, points.Select(point => point.Command).ToArray());
        CollectionAssert.AreEqual(
            new[] { FaultStage.Command, FaultStage.StoreWrite, FaultStage.Command }, points.Select(point => point.Stage).ToArray());
        Assert.AreEqual("k", points[0].Path);
        Assert.IsNull(points[2].Path);
        Assert.AreEqual("alice", points[0].Account);
        Assert.AreEqual("memcached", points[0].Scheme);
        Assert.AreEqual(7, points[0].ExchangeId);
    }
}
