using System.Text;

namespace Surl.McpServing;

// ADR-0257: a tool call has a time limit on the session's clock, and the host may refuse every call before its handler runs.
[TestClass]
public sealed class McpToolCallLimitTests
{
    private const string Initialize =
        """{"jsonrpc":"2.0","id":0,"method":"initialize","params":{"protocolVersion":"2025-06-18","capabilities":{}}}""";

    private const string Call = """{"jsonrpc":"2.0","id":5,"method":"tools/call","params":{"name":"t"}}""";

    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(30);

    [TestMethod]
    public async Task AnswerCall_HandlerNeverCompletes_IsAnsweredIsErrorOnceTheLimitPassesAndIsToldToStop()
    {
        var clock = new ManualTimeProvider();
        var neverDone = new TaskCompletionSource<McpToolResult>();
        var handlerToken = CancellationToken.None;
        List<string> reports = [];
        var dispatcher = await InitializedAsync(
            (_, token) =>
            {
                handlerToken = token;
                return neverDone.Task;
            },
            new McpSessionOptions(Server(), reportHandlerFailure: reports.Add, toolCallTimeLimit: Limit, timeProvider: clock));

        var answering = AnswerAsync(dispatcher, CancellationToken.None);
        Assert.IsFalse(answering.IsCompleted);
        Assert.AreEqual(Limit, clock.DueTime);
        clock.Elapse();
        var response = await answering;

        Assert.AreEqual(
            """{"jsonrpc":"2.0","id":5,"result":{"content":[{"type":"text","text":"The tool t did not answer within 30 seconds and was told to stop. It may still finish: check what it changed before calling it again."}],"isError":true}}""",
            response);
        Assert.IsTrue(handlerToken.IsCancellationRequested);
        CollectionAssert.AreEqual(new[] { "tools/call t failed: System.TimeoutException: no answer within 30 s" }, reports);
    }

    [TestMethod]
    public async Task AnswerCall_HandlerCompletesWithinTheLimit_IsAnsweredWithItsResult()
    {
        var done = new TaskCompletionSource<McpToolResult>();
        var dispatcher = await InitializedAsync(
            (_, _) => done.Task, new McpSessionOptions(Server(), toolCallTimeLimit: Limit, timeProvider: new ManualTimeProvider()));

        var answering = AnswerAsync(dispatcher, CancellationToken.None);
        done.SetResult(new McpToolResult(["ok"]));

        Assert.AreEqual("""{"jsonrpc":"2.0","id":5,"result":{"content":[{"type":"text","text":"ok"}],"isError":false}}""", await answering);
    }

    [TestMethod]
    public async Task AnswerCall_CancelledByTheClientWithinTheLimit_GetsNoResponse()
    {
        using var client = new CancellationTokenSource();
        var dispatcher = await InitializedAsync(
            async (_, token) =>
            {
                await Task.Delay(Timeout.InfiniteTimeSpan, token);
                return new McpToolResult(["never"]);
            },
            new McpSessionOptions(Server(), toolCallTimeLimit: Limit, timeProvider: new ManualTimeProvider()));

        var answering = dispatcher.AnswerAsync(Encoding.UTF8.GetBytes(Call), client.Token);
        await client.CancelAsync();

        Assert.IsNull(await answering);
    }

    [TestMethod]
    public async Task AnswerCall_RefusedByTheHost_IsAnsweredIsErrorWithoutRunningTheHandler()
    {
        var dispatcher = await InitializedAsync(
            (_, _) => throw new AssertFailedException("The handler ran."),
            new McpSessionOptions(Server(), findToolCallRefusal: () => "off"));

        Assert.AreEqual(
            """{"jsonrpc":"2.0","id":5,"result":{"content":[{"type":"text","text":"off"}],"isError":true}}""",
            await AnswerAsync(dispatcher, CancellationToken.None));
    }

    [TestMethod]
    public async Task AnswerCall_HostRefusesNothing_RunsTheHandler()
    {
        var dispatcher = await InitializedAsync(
            (_, _) => Task.FromResult(new McpToolResult(["ran"])), new McpSessionOptions(Server(), findToolCallRefusal: () => null));

        StringAssert.Contains(await AnswerAsync(dispatcher, CancellationToken.None), "ran");
    }

    [TestMethod]
    public void Constructor_NoLimitGiven_HasNoLimitAndTheSystemClock()
    {
        var options = new McpSessionOptions(Server());

        Assert.IsNull(options.ToolCallTimeLimit);
        Assert.IsNull(options.ToolCallRefusalFinder);
        Assert.AreSame(TimeProvider.System, options.TimeProvider);
    }

    [TestMethod]
    public void Constructor_LimitNotMoreThanZero_ThrowsArgumentOutOfRangeException()
    {
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new McpSessionOptions(Server(), toolCallTimeLimit: TimeSpan.Zero));
    }

    private static McpServerInfo Server() => new("s", null, "1");

    private static async Task<McpRequestDispatcher> InitializedAsync(
        Func<System.Text.Json.JsonElement, CancellationToken, Task<McpToolResult>> handler, McpSessionOptions options)
    {
        McpServerRegistry registry = new();
        registry.AddTool(new McpTool("t", null, "d", """{"type":"object"}""", handler));
        McpRequestDispatcher dispatcher = new(registry, options);
        await dispatcher.AnswerAsync(Encoding.UTF8.GetBytes(Initialize), CancellationToken.None);
        return dispatcher;
    }

    private static async Task<string> AnswerAsync(McpRequestDispatcher dispatcher, CancellationToken cancellationToken) =>
        Encoding.UTF8.GetString((await dispatcher.AnswerAsync(Encoding.UTF8.GetBytes(Call), cancellationToken))!);

    // A clock whose one timer fires only when the test says the time has passed.
    private sealed class ManualTimeProvider : TimeProvider
    {
        private ManualTimer? _timer;

        public TimeSpan DueTime => _timer!.DueTime;

        public void Elapse() => _timer!.Fire();

        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period) =>
            _timer = new ManualTimer(() => callback(state), dueTime);

        private sealed class ManualTimer(Action fire, TimeSpan dueTime) : ITimer
        {
            public TimeSpan DueTime { get; } = dueTime;

            public void Fire() => fire();

            public bool Change(TimeSpan dueTime, TimeSpan period) => true;

            public void Dispose()
            {
            }

            public ValueTask DisposeAsync() => ValueTask.CompletedTask;
        }
    }
}
