using System.Net;
using System.Text;
using Surl.Content;
using Surl.Protocol.Abstractions;
using Surl.WebSocket;

namespace Surl.Protocol.Ws;

/// <summary>
/// What every <see cref="WsProtocolServer"/> test shares: a served root in memory, a fixed
/// clock, the exchange context, and the recorded upgrade request of upstream curl 8.21.0.
/// </summary>
internal static class WsServerHarness
{
    public static readonly string Root = Path.Join(Path.GetTempPath(), "surl-ws-tests");

    public static readonly DateTimeOffset Now = new(2026, 9, 28, 12, 0, 0, TimeSpan.Zero);

    /// <summary>
    /// The longest a test waits for an exchange to end: far beyond any exchange here, which ends
    /// in milliseconds, so a regression that leaves one waiting fails the test instead of
    /// hanging the run.
    /// </summary>
    public static readonly TimeSpan ExchangeEndTimeout = TimeSpan.FromSeconds(30);

    /// <summary>
    /// The 101 the recorded upgrade request is answered with, which pinned upstream curl
    /// completed with exit 0 (Fixtures/upgrade-101/transcript.txt).
    /// </summary>
    public const string Recorded101Head =
        "HTTP/1.1 101 Switching Protocols\r\n"
        + "Date: Mon, 28 Sep 2026 12:00:00 GMT\r\n"
        + "Server: surl\r\n"
        + "Upgrade: websocket\r\n"
        + "Connection: Upgrade\r\n"
        + "Sec-WebSocket-Accept: ktpdlwK4CWD8HWwKyLX0kug7bZ8=\r\n"
        + "\r\n";

    /// <summary>
    /// Everything the recorded upgrade request for <c>/chat</c> is answered with: the 101, the
    /// file <c>chat</c> as one binary frame, and the empty CLOSE - the reply pinned upstream curl
    /// completed with exit 0, writing <c>chat</c> (Fixtures/file-chat).
    /// </summary>
    public const string Recorded101Response = Recorded101Head + "\u0082\u0004chat" + "\x88\x00";

    public static UnitTestInMemoryContentFileSystem StandardFileSystem() => new UnitTestInMemoryContentFileSystem()
        .AddDirectory(Root)
        .AddFile(Path.Join(Root, "chat"), Encoding.ASCII.GetBytes("chat"), Now)
        .AddFile(Path.Join(Root, "file.txt"), Encoding.ASCII.GetBytes("file"), Now)
        .AddDirectory(Path.Join(Root, "sub"));

    public static WsProtocolServer Server(IAuthenticationPolicy? policy = null, bool listDirectories = false) => new(
        new ContentStore(Root, StandardFileSystem(), new ContentExposureOptions { ListDirectories = listDirectories }),
        policy ?? new AnonymousAuthenticationPolicy());

    /// <summary>
    /// A server over <paramref name="fileSystem"/> that sends paths, or echoes when
    /// <paramref name="echoesMessages"/> is set (<c>--ws-echo</c>).
    /// </summary>
    public static WsProtocolServer Server(UnitTestInMemoryContentFileSystem fileSystem, bool echoesMessages, bool listDirectories = false) => new(
        new ContentStore(Root, fileSystem, new ContentExposureOptions { ListDirectories = listDirectories }),
        new AnonymousAuthenticationPolicy(),
        echoesMessages);

    public static ExchangeContext Context(IExchangeLog log, TimeProvider timeProvider, CancellationToken cancellationToken, ExchangeLimits? limits = null) => new(
        1,
        new ListenUrl("ws", "127.0.0.1", 18301).WithBoundPort(18301),
        new IPEndPoint(IPAddress.Loopback, 18301),
        new IPEndPoint(IPAddress.Loopback, 50000),
        log,
        timeProvider,
        cancellationToken)
    {
        Limits = limits ?? ExchangeLimits.Default,
    };

    public static byte[] Latin1Bytes(string text) => Encoding.Latin1.GetBytes(text);

    public static string Latin1(byte[] bytes) => Encoding.Latin1.GetString(bytes);

    /// <summary>
    /// The recorded upgrade request (<c>curl -sS ws://127.0.0.1:18301/chat</c>) as text.
    /// </summary>
    public static string RecordedUpgradeRequest() => Latin1(RecordedFixture.ReadRequestBytes("upgrade-101"));

    /// <summary>
    /// The recorded upgrade request with <paramref name="oldText"/> replaced, for a defect
    /// curl itself never sends.
    /// </summary>
    public static byte[] RecordedUpgradeRequestWith(string oldText, string newText)
    {
        var request = RecordedUpgradeRequest();
        Assert.Contains(oldText, request);

        return Latin1Bytes(request.Replace(oldText, newText, StringComparison.Ordinal));
    }

    /// <summary>
    /// A refusal ADR-0071 decision 1 writes: Date, Server, the refusal's own fields,
    /// Content-Length: 0 and Connection: close.
    /// </summary>
    public static string Refusal(string statusLine, params string[] fields) =>
        $"HTTP/1.1 {statusLine}\r\nDate: Mon, 28 Sep 2026 12:00:00 GMT\r\nServer: surl\r\n"
        + string.Concat(fields.Select(field => field + "\r\n"))
        + "Content-Length: 0\r\nConnection: close\r\n\r\n";

    public static async Task<(InMemoryConnection Connection, RecordingExchangeLog Log)> ServeAsync(
        IEnumerable<ReadOnlyMemory<byte>> chunks, CancellationToken cancellationToken, IAuthenticationPolicy? policy = null, ExchangeLimits? limits = null, bool listDirectories = false)
    {
        var connection = new InMemoryConnection(chunks);
        var log = new RecordingExchangeLog();

        await WithinTimeout(Server(policy, listDirectories).ServeAsync(connection, Context(log, new ManualTimeProvider(Now), cancellationToken, limits)));

        return (connection, log);
    }

    /// <summary>
    /// Serves the recorded upgrade request for <c>/chat</c> followed by
    /// <paramref name="clientFrames"/>, then the client's half-close.
    /// </summary>
    public static async Task<(InMemoryConnection Connection, RecordingExchangeLog Log)> ServeFramesAsync(
        bool echoesMessages, CancellationToken cancellationToken, ExchangeLimits? limits = null, UnitTestInMemoryContentFileSystem? fileSystem = null, params byte[][] clientFrames)
    {
        var connection = new InMemoryConnection([RecordedFixture.ReadRequestBytes("upgrade-101"), .. clientFrames.Select(frame => new ReadOnlyMemory<byte>(frame))]);
        var log = new RecordingExchangeLog();

        await WithinTimeout(Server(fileSystem ?? StandardFileSystem(), echoesMessages).ServeAsync(connection, Context(log, new ManualTimeProvider(Now), cancellationToken, limits)));

        return (connection, log);
    }

    /// <summary>
    /// How many timers an exchange has created once its lingering close's timer exists: the head
    /// timeout's, then the linger's.
    /// </summary>
    public const int TimersCreatedWhenLingering = 2;

    /// <summary>
    /// The same count when a refusal, or the <c>CLOSE</c> <c>1001</c> at a limit, is written first:
    /// the head timeout's timer, that write deadline's, then the linger's. The write deadline is
    /// as long as the linger and still live when the half-close completes, so a clock advanced on
    /// any earlier signal fires it instead, and the linger's timer, created afterwards, never falls
    /// due (BL-1110, BL-1910).
    /// </summary>
    public const int TimersCreatedWhenLingeringAfterAWriteDeadline = 3;

    /// <summary>
    /// Once the server has half-closed and its lingering close is waiting, runs the linger's
    /// one second out and waits for the exchange to end.
    /// </summary>
    public static async Task EndLingeringCloseAsync(ManualTimeProvider clock, InMemoryConnection connection, Task serving, int timersCreatedWhenLingering = TimersCreatedWhenLingering)
    {
        await WaitForLingeringCloseAsync(clock, connection, timersCreatedWhenLingering);
        clock.Advance(WebSocketLingeringClose.MaxLingerTime);

        await WithinTimeout(serving);
    }

    /// <summary>
    /// The exchange <paramref name="serving"/>, failed with <see cref="TimeoutException"/> if it
    /// has not ended within <see cref="ExchangeEndTimeout"/>.
    /// </summary>
    public static Task WithinTimeout(Task serving) => serving.WaitAsync(ExchangeEndTimeout);

    /// <summary>
    /// Waits until the server has half-closed and its lingering close's timer runs.
    /// </summary>
    /// <param name="clock">The exchange's fake clock.</param>
    /// <param name="connection">The connection the server half-closes.</param>
    /// <param name="timersCreatedWhenLingering">
    /// How many timers the exchange has created once its lingering close's timer exists:
    /// <see cref="TimersCreatedWhenLingering"/> or
    /// <see cref="TimersCreatedWhenLingeringAfterAWriteDeadline"/>.
    /// </param>
    public static async Task WaitForLingeringCloseAsync(ManualTimeProvider clock, InMemoryConnection connection, int timersCreatedWhenLingering = TimersCreatedWhenLingering)
    {
        var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(10);
        while ((!connection.WritesCompleted || clock.CreatedTimerCount < timersCreatedWhenLingering) && DateTime.UtcNow < deadline)
        {
            await Task.Delay(TimeSpan.FromMilliseconds(1));
        }

        Assert.IsTrue(connection.WritesCompleted);
        Assert.AreEqual(timersCreatedWhenLingering, clock.CreatedTimerCount);
        await WaitForTimersAsync(clock, 1);
    }

    /// <summary>
    /// Waits, at most ten seconds of real time, until <paramref name="condition"/> holds.
    /// </summary>
    public static async Task WaitUntilAsync(Func<bool> condition)
    {
        var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(10);
        while (!condition() && DateTime.UtcNow < deadline)
        {
            await Task.Delay(TimeSpan.FromMilliseconds(1));
        }

        Assert.IsTrue(condition());
    }

    public static async Task WaitForTimersAsync(ManualTimeProvider clock, int count)
    {
        var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(10);
        while (clock.ActiveTimerCount != count && DateTime.UtcNow < deadline)
        {
            await Task.Delay(TimeSpan.FromMilliseconds(1));
        }

        Assert.AreEqual(count, clock.ActiveTimerCount);
    }
}
