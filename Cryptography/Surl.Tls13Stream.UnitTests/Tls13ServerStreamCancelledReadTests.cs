using Surl.Tls13;

namespace Surl.Tls13Stream;

/// <summary>
/// A read cancelled part way leaves the stream usable (BL-3010): TLS is a stream of records (RFC 8446 section 5.1),
/// so a byte taken from the transport and dropped would put every later record out of step.
/// </summary>
[TestClass]
public sealed class Tls13ServerStreamCancelledReadTests
{
    private static readonly byte[] Record = [23, 3, 3, 0, 4, 1, 2, 3, 4];

    // A server that never sends fails the test instead of holding it.
    private static Task<TlsInnerPlaintext?> ReadFromServerAsync(UnitTestEstablished established) =>
        established.Client.ReadProtectedAsync().WaitAsync(TimeSpan.FromSeconds(10));

    [TestMethod]
    [DataRow(2, 0, DisplayName = "inside the header")]
    [DataRow(7, 0, DisplayName = "inside the body")]
    [DataRow(2, 2, DisplayName = "inside a header the caller had already read")]
    [DataRow(7, 7, DisplayName = "inside a body the caller had already read part of")]
    public async Task ReadRecordAsync_CancelledInsideARecord_ReadsTheWholeRecordNext(int arrived, int alreadyRead)
    {
        var (serverEnd, clientEnd) = UnitTestDuplex.CreatePair();
        var reader = new Tls13RecordReader(serverEnd, Record.AsMemory(0, alreadyRead));
        await clientEnd.WriteAsync(Record.AsMemory(alreadyRead, arrived - alreadyRead));
        using var cancellation = new CancellationTokenSource();
        var cancelled = reader.ReadRecordAsync(cancellation.Token).AsTask();
        await cancellation.CancelAsync();
        await Assert.ThrowsAsync<OperationCanceledException>(() => cancelled);
        await clientEnd.WriteAsync(Record.AsMemory(arrived));
        await clientEnd.WriteAsync(Record);

        var first = await reader.ReadRecordAsync(CancellationToken.None).AsTask().WaitAsync(TimeSpan.FromSeconds(10));
        var second = await reader.ReadRecordAsync(CancellationToken.None).AsTask().WaitAsync(TimeSpan.FromSeconds(10));

        CollectionAssert.AreEqual(Record, first);
        CollectionAssert.AreEqual(Record, second);
    }

    [TestMethod]
    public async Task ReadAsync_ABadRecordFoundWhileTheClientIsNotReading_ThrowsTheFaultNotTheCancellation()
    {
        await using var established = await UnitTestEstablished.CreateAsync();
        var release = new TaskCompletionSource();
        established.ServerEnd.WritesHeld = release.Task;
        await established.Client.SendRecordAsync(established.Client.CorruptedRecord(TlsContentType.ApplicationData, 1));
        using var cancellation = new CancellationTokenSource();
        var read = established.Stream.ReadAsync(new byte[1], cancellation.Token).AsTask();
        await cancellation.CancelAsync();

        var thrown = await Assert.ThrowsAsync<Exception>(() => read);
        release.SetResult();
        var alert = Assert.IsInstanceOfType<TlsAlertException>(thrown);

        Assert.AreEqual(TlsAlert.BadRecordMac, alert.Alert);
        CollectionAssert.AreEqual(new byte[] { 2, 20 }, (await ReadFromServerAsync(established))!.Content);
    }

    [TestMethod]
    public async Task ReadAsync_CancelledWhileAnsweringAKeyUpdate_StillSendsItBeforeTheNextData()
    {
        await using var established = await UnitTestEstablished.CreateAsync();
        var release = new TaskCompletionSource();
        established.ServerEnd.WritesHeld = release.Task;
        await established.Client.SendKeyUpdateAsync(1);
        using var cancellation = new CancellationTokenSource();
        var read = established.Stream.ReadAsync(new byte[1], cancellation.Token).AsTask();
        await cancellation.CancelAsync();
        await Assert.ThrowsAsync<OperationCanceledException>(() => read);

        var written = established.Stream.WriteAsync(new byte[] { 7 }).AsTask();
        release.SetResult();
        await written;
        var keyUpdate = await ReadFromServerAsync(established);
        established.Client.UpdateReadKeys();
        var data = await ReadFromServerAsync(established);

        CollectionAssert.AreEqual(new byte[] { 24, 0, 0, 1, 0 }, keyUpdate!.Content);
        CollectionAssert.AreEqual(new byte[] { 7 }, data!.Content);
    }

    [TestMethod]
    public async Task ReadAsync_CancelledWhileAnsweringCloseNotify_StillSendsIt()
    {
        await using var established = await UnitTestEstablished.CreateAsync();
        var release = new TaskCompletionSource();
        established.ServerEnd.WritesHeld = release.Task;
        await established.Client.SendAsync(TlsContentType.Alert, 1, 0);
        using var cancellation = new CancellationTokenSource();
        var read = established.Stream.ReadAsync(new byte[1], cancellation.Token).AsTask();
        await cancellation.CancelAsync();
        await Assert.ThrowsAsync<OperationCanceledException>(() => read);
        release.SetResult();

        Assert.AreEqual(0, await established.Stream.ReadAsync(new byte[1]));
        CollectionAssert.AreEqual(new byte[] { 1, 0 }, (await ReadFromServerAsync(established))!.Content);
    }
}
