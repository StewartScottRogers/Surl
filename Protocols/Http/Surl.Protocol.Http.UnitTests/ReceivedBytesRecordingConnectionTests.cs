using System.Net;
using Surl.Protocol.Abstractions;

namespace Surl.Protocol.Http;

[TestClass]
public sealed class ReceivedBytesRecordingConnectionTests
{
    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public async Task ReceivedSegmentLog_TwoConnectionsAndAnEscapedLongRead_ListsEachReadInArrivalOrder()
    {
        var local = new IPEndPoint(IPAddress.Loopback, 1);
        var remote = new IPEndPoint(IPAddress.Loopback, 2);
        var replies = new HttpUpstreamTestCaseReplies(new Dictionary<string, byte[]>(), []);
        Assert.AreEqual(string.Empty, replies.ReceivedSegmentLog);
        var first = new ReceivedBytesRecordingConnection(
            new InMemoryConnection([System.Text.Encoding.Latin1.GetBytes("GET /\\\r\n\x01\xff"), "aaa"u8.ToArray(), new byte[300]], local, remote), replies);
        var second = new ReceivedBytesRecordingConnection(new InMemoryConnection([new byte[] { 0x41 }], local, remote), replies);
        var buffer = new byte[400];

        await first.ReadAsync(buffer, TestContext.CancellationToken);
        await second.ReadAsync(buffer, TestContext.CancellationToken);
        await first.ReadAsync(buffer, TestContext.CancellationToken);
        await first.ReadAsync(buffer, TestContext.CancellationToken);
        replies.RecordReceived("[DISCONNECT]\n"u8);

        var expectedLong = string.Concat(Enumerable.Repeat("\\x00", 200)) + "...";
        Assert.AreEqual(
            "connection #1 read 1 (10 bytes): GET /\\\\\\r\\n\\x01\\xff\n"
            + "connection #2 read 1 (1 bytes): A\n"
            + "connection #1 read 2 (3 bytes): aaa\n"
            + $"connection #1 read 3 (300 bytes): {expectedLong}\n"
            + "connection #0 read 1 (13 bytes): [DISCONNECT]\\n",
            replies.ReceivedSegmentLog);
    }

    [TestMethod]
    public async Task ReadAsync_RecordsWhatWasReadAndWrapsEverythingElse()
    {
        var local = new IPEndPoint(IPAddress.Loopback, 1);
        var remote = new IPEndPoint(IPAddress.Loopback, 2);
        var inner = new InMemoryConnection([new byte[] { 1, 2, 3 }], local, remote);
        var replies = new HttpUpstreamTestCaseReplies(new Dictionary<string, byte[]>(), []);
        var connection = new ReceivedBytesRecordingConnection(inner, replies);
        var buffer = new byte[8];

        var read = await connection.ReadAsync(buffer, TestContext.CancellationToken);
        await connection.WriteAsync(new byte[] { 9 }, TestContext.CancellationToken);
        var tls = await connection.UpgradeToTlsAsync(TestContext.CancellationToken);
        await connection.CompleteWritesAsync(TestContext.CancellationToken);
        connection.Abort();
        await connection.DisposeAsync();

        Assert.AreEqual(3, read);
        CollectionAssert.AreEqual(new byte[] { 1, 2, 3 }, replies.ReceivedBytes);
        CollectionAssert.AreEqual(new byte[] { 9 }, inner.WrittenBytes);
        Assert.AreSame(local, connection.LocalEndPoint);
        Assert.AreSame(remote, connection.RemoteEndPoint);
        Assert.AreSame(tls, connection.TlsSession);
        Assert.IsTrue(inner.WritesCompleted);
        Assert.IsTrue(inner.Aborted);
        Assert.IsTrue(inner.Disposed);
    }
}
