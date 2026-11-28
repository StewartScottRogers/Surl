using static Surl.Extended.Protocol.Redis.RedisTestExchanges;

namespace Surl.Extended.Protocol.Redis;

/// <summary>How a connection's replies and pub/sub messages are written (BL-491; ADR-0106 decision 6).</summary>
[TestClass]
public sealed class RedisReplyWriterTests
{
    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public async Task Deliver_WithinTheBound_WritesTheMessageAfterTheReplies()
    {
        var connection = Connection([], peerHalfCloses: false);
        var writer = new RedisReplyWriter(connection, 8, TestContext.CancellationToken);

        await writer.WriteAsync("+OK\r\n"u8.ToArray());
        writer.Deliver("12345678"u8.ToArray());
        writer.Deliver("ab"u8.ToArray());

        Assert.AreEqual("+OK\r\n12345678ab", Written(connection));
        Assert.IsFalse(writer.IsClosedByWriter);
    }

    [TestMethod]
    public async Task Deliver_AfterWritesAreComplete_ClosesTheConnection()
    {
        var connection = Connection([], peerHalfCloses: false);
        var writer = new RedisReplyWriter(connection, 100, TestContext.CancellationToken);
        await writer.CompleteWritesAsync();

        writer.Deliver("x"u8.ToArray());

        Assert.IsTrue(writer.IsClosedByWriter);
        Assert.IsTrue(writer.Token.IsCancellationRequested);
        Assert.IsEmpty(Written(connection));
    }

    [TestMethod]
    public void Deliver_AfterTheConnectionWasAborted_ClosesTheConnection()
    {
        var connection = Connection([], peerHalfCloses: false);
        var writer = new RedisReplyWriter(connection, 100, TestContext.CancellationToken);
        connection.Abort();

        writer.Deliver("x"u8.ToArray());

        Assert.IsTrue(writer.IsClosedByWriter);
        Assert.IsEmpty(Written(connection));
    }

    [TestMethod]
    public async Task Deliver_AfterTheConnectionWasDisposed_ClosesTheConnection()
    {
        var connection = Connection([], peerHalfCloses: false);
        var writer = new RedisReplyWriter(connection, 100, TestContext.CancellationToken);
        await connection.DisposeAsync();

        writer.Deliver("x"u8.ToArray());

        Assert.IsTrue(writer.IsClosedByWriter);
        Assert.IsEmpty(Written(connection));
    }

    [TestMethod]
    public void Deliver_AfterTheExchangeWasCancelled_ClosesTheConnection()
    {
        var connection = Connection([], peerHalfCloses: false);
        using var exchange = new CancellationTokenSource();
        var writer = new RedisReplyWriter(connection, 100, exchange.Token);
        exchange.Cancel();

        writer.Deliver("x"u8.ToArray());

        Assert.IsTrue(writer.IsClosedByWriter);
        Assert.IsEmpty(Written(connection));
    }

    [TestMethod]
    public async Task WriteLastReplyAsync_AMessageDeliveredWhileItIsWritten_IsNeverWritten()
    {
        var connection = new WriteStallingConnection(writesBeforeStalling: 0);
        var writer = new RedisReplyWriter(connection, 100, TestContext.CancellationToken);

        var lastReply = writer.WriteLastReplyAsync("-ERR x\r\n"u8.ToArray(), TestContext.CancellationToken);
        writer.Deliver("message"u8.ToArray());
        connection.ResumeReading();
        await lastReply;
        // Waits for the writer's gate behind the message.
        await writer.CompleteWritesAsync();

        Assert.AreEqual("-ERR x\r\n", connection.Written);
        Assert.IsTrue(connection.WritesCompleted);
        Assert.IsFalse(writer.IsClosedByWriter);
    }

    [TestMethod]
    public void Deliver_PastTheBound_ClosesTheConnectionWithoutWriting()
    {
        var connection = Connection([], peerHalfCloses: false);
        var writer = new RedisReplyWriter(connection, 4, TestContext.CancellationToken);

        writer.Deliver("12345"u8.ToArray());

        Assert.IsTrue(writer.IsClosedByWriter);
        Assert.IsEmpty(Written(connection));
    }
}
