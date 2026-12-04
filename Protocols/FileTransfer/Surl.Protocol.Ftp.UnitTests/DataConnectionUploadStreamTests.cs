using System.Net;
using Surl.Protocol.Abstractions;
using static Surl.Protocol.Ftp.FtpTestExchange;

namespace Surl.Protocol.Ftp;

[TestClass]
public sealed class DataConnectionUploadStreamTests
{
    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public async Task ReadAsync_ArrayOverload_OpensTheDataConnectionOnceAndReadsIt()
    {
        var dataConnection = new InMemoryConnection(Ascii("abc"));
        var openingReplies = 0;
        await using var stream = await StreamOverAsync(dataConnection, () => openingReplies++);
        var buffer = new byte[8];

        var first = await stream.ReadAsync(buffer, 1, 7, TestContext.CancellationToken);
        var second = await stream.ReadAsync(buffer, 0, 8, TestContext.CancellationToken);

        Assert.AreEqual(3, first);
        Assert.AreEqual((byte)'a', buffer[1]);
        Assert.AreEqual(0, second);
        Assert.AreEqual(1, openingReplies);
    }

    [TestMethod]
    public async Task DisposeAsync_BeforeAnyRead_OpensNothing()
    {
        var dataConnection = new InMemoryConnection([]);
        var stream = await StreamOverAsync(dataConnection, () => { });

        await stream.DisposeAsync();
        stream.AbortConnection();

        Assert.IsFalse(dataConnection.Disposed);
        Assert.IsFalse(dataConnection.Aborted);
    }

    [TestMethod]
    public async Task OpenIfUnopenedThenCloseConnectionAsync_BeforeAnyRead_OpensItThenDisposesItWithoutAReset()
    {
        var dataConnection = new InMemoryConnection(Ascii("abc"));
        var openingReplies = 0;
        await using var stream = await StreamOverAsync(dataConnection, () => openingReplies++);

        await stream.OpenIfUnopenedThenCloseConnectionAsync();
        stream.AbortConnection();

        Assert.AreEqual(1, openingReplies);
        Assert.IsTrue(dataConnection.Disposed);
        Assert.IsTrue(dataConnection.WritesCompleted);
        Assert.IsFalse(dataConnection.Aborted);
    }

    [TestMethod]
    public async Task OpenIfUnopenedThenCloseConnectionAsync_AfterARead_DisposesTheOpenConnectionWithoutOpeningAgain()
    {
        var dataConnection = new InMemoryConnection(Ascii("abc"));
        var openingReplies = 0;
        await using var stream = await StreamOverAsync(dataConnection, () => openingReplies++);
        var read = await stream.ReadAsync(new byte[8], TestContext.CancellationToken);

        await stream.OpenIfUnopenedThenCloseConnectionAsync();

        Assert.AreEqual(3, read);
        Assert.AreEqual(1, openingReplies);
        Assert.IsTrue(dataConnection.Disposed);
        Assert.IsFalse(dataConnection.Aborted);
    }

    [TestMethod]
    public async Task Members_ThatAConnectionCannotHonour_Throw()
    {
        await using var stream = await StreamOverAsync(new InMemoryConnection([]), () => { });

        Assert.IsTrue(stream.CanRead);
        Assert.IsFalse(stream.CanSeek);
        Assert.IsFalse(stream.CanWrite);
        Assert.IsFalse(stream.ConnectionReadFailed);
        stream.Flush();
        Assert.ThrowsExactly<NotSupportedException>(() => stream.Length);
        Assert.ThrowsExactly<NotSupportedException>(() => stream.Position);
        Assert.ThrowsExactly<NotSupportedException>(() => stream.Position = 0);
        Assert.ThrowsExactly<NotSupportedException>(() => stream.Read(new byte[1], 0, 1));
        Assert.ThrowsExactly<NotSupportedException>(() => stream.Seek(0, SeekOrigin.Begin));
        Assert.ThrowsExactly<NotSupportedException>(() => stream.SetLength(0));
        Assert.ThrowsExactly<NotSupportedException>(() => stream.Write(new byte[1], 0, 1));
    }

    [TestMethod]
    public async Task OpenIfUnopenedThenCloseConnectionAsync_ClientKeepsSendingThenHalfCloses_ReadsItAllBeforeClosing()
    {
        var dataConnection = new InMemoryConnection([new byte[10000], new byte[10000], new byte[5000]]);
        await using var stream = await StreamOverAsync(dataConnection, () => { });

        await stream.OpenIfUnopenedThenCloseConnectionAsync();

        Assert.IsTrue(dataConnection.Disposed);
        Assert.IsFalse(dataConnection.Aborted);
    }

    [TestMethod]
    public async Task OpenIfUnopenedThenCloseConnectionAsync_ClientGoesQuiet_ClosesAfterTheIdleLimit()
    {
        var clock = new ManualTimeProvider();
        var dataConnection = new InMemoryConnection([new byte[100]], peerHalfClosesWhenExhausted: false);
        await using var stream = await StreamOverAsync(dataConnection, () => { }, clock);

        var closing = stream.OpenIfUnopenedThenCloseConnectionAsync().AsTask();
        while (clock.PendingTimerCount < 2)
        {
            await Task.Delay(10, TestContext.CancellationToken);
        }

        Assert.IsFalse(dataConnection.Disposed);
        clock.Advance(DataConnectionUploadStream.RefusedUploadIdleLimit);
        await closing.WaitAsync(TimeSpan.FromSeconds(10), TestContext.CancellationToken);

        Assert.IsTrue(dataConnection.Disposed);
        Assert.IsFalse(dataConnection.Aborted);
    }

    [TestMethod]
    public async Task OpenIfUnopenedThenCloseConnectionAsync_ClientStallsForSeveralSeconds_KeepsWaitingForIt()
    {
        var clock = new ManualTimeProvider();
        var dataConnection = new InMemoryConnection([new byte[100]], peerHalfClosesWhenExhausted: false);
        await using var stream = await StreamOverAsync(dataConnection, () => { }, clock);

        var closing = stream.OpenIfUnopenedThenCloseConnectionAsync().AsTask();
        while (clock.PendingTimerCount < 2)
        {
            await Task.Delay(10, TestContext.CancellationToken);
        }

        // A slow or starved runner can stall a client past the earlier 2 s without it being done.
        clock.Advance(TimeSpan.FromSeconds(5));

        Assert.IsFalse(closing.IsCompleted);
        Assert.IsFalse(dataConnection.Disposed);
        clock.Advance(DataConnectionUploadStream.RefusedUploadIdleLimit);
        await closing.WaitAsync(TimeSpan.FromSeconds(10), TestContext.CancellationToken);
        Assert.IsTrue(dataConnection.Disposed);
    }

    [TestMethod]
    public async Task OpenIfUnopenedThenCloseConnectionAsync_ClientResets_ClosesWithoutThrowing()
    {
        var dataConnection = new InMemoryConnection([new byte[100]], peerResetsWhenExhausted: true);
        await using var stream = await StreamOverAsync(dataConnection, () => { });

        await stream.OpenIfUnopenedThenCloseConnectionAsync();

        Assert.IsTrue(dataConnection.Disposed);
    }

    [TestMethod]
    public async Task OpenIfUnopenedThenCloseConnectionAsync_ExchangeEnds_ClosesWithoutThrowing()
    {
        using var ended = new CancellationTokenSource();
        var dataConnection = new InMemoryConnection([], peerHalfClosesWhenExhausted: false);
        await using var stream = await StreamOverAsync(dataConnection, () => { }, exchangeCancellation: ended.Token);

        var closing = stream.OpenIfUnopenedThenCloseConnectionAsync().AsTask();
        await ended.CancelAsync();
        await closing.WaitAsync(TimeSpan.FromSeconds(10), TestContext.CancellationToken);

        Assert.IsTrue(dataConnection.Disposed);
    }

    private async Task<DataConnectionUploadStream> StreamOverAsync(
        IConnection dataConnection, Action onOpeningReply, ManualTimeProvider? clock = null, CancellationToken? exchangeCancellation = null)
    {
        clock ??= new ManualTimeProvider();
        var passiveEndPoint = new IPEndPoint(IPAddress.Loopback, 50100);
        var context = Context(
            clock,
            TestContext.CancellationToken,
            dataConnections: new InMemoryDataConnections().ScriptPassiveListener(passiveEndPoint, dataConnection));
        var dataConnections = new FtpDataConnections(new InMemoryConnection([]), context);
        await dataConnections.AnswerExtendedPassiveAsync(null);

        return new DataConnectionUploadStream(dataConnections, () =>
        {
            onOpeningReply();
            return ValueTask.CompletedTask;
        }, clock, exchangeCancellation ?? TestContext.CancellationToken);
    }
}
