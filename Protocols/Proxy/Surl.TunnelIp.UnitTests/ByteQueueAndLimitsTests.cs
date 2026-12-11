namespace Surl.TunnelIp;

[TestClass]
public sealed class ByteQueueAndLimitsTests
{
    [TestMethod]
    public void Enqueue_MoreThanCapacity_TakesOnlyWhatFits()
    {
        var queue = new ByteQueue(4);

        var accepted = queue.Enqueue(new byte[] { 1, 2, 3, 4, 5, 6 });

        Assert.AreEqual(4, accepted);
        Assert.AreEqual(4, queue.Count);
        Assert.AreEqual(0, queue.Free);
        Assert.AreEqual(0, queue.Enqueue(new byte[] { 7 }));
    }

    [TestMethod]
    public void Dequeue_AfterWrapping_KeepsTheOrder()
    {
        var queue = new ByteQueue(300);
        queue.Enqueue(new byte[250]);
        queue.Discard(200);
        var tail = Enumerable.Range(1, 120).Select(value => (byte)value).ToArray();

        queue.Enqueue(tail);
        var skipped = new byte[50];
        queue.Dequeue(skipped);
        var rest = new byte[300];
        var count = queue.Dequeue(rest);

        Assert.AreEqual(120, count);
        CollectionAssert.AreEqual(tail, rest[..120]);
        Assert.AreEqual(0, queue.Count);
    }

    [TestMethod]
    public void Enqueue_PastTheFirstAllocation_GrowsAndKeepsWhatWasQueued()
    {
        var queue = new ByteQueue(1000);
        queue.Enqueue(Enumerable.Range(0, 200).Select(value => (byte)value).ToArray());
        queue.Discard(100);

        queue.Enqueue(new byte[300]);
        var all = new byte[400];
        var count = queue.Dequeue(all);

        Assert.AreEqual(400, count);
        Assert.AreEqual((byte)100, all[0]);
        Assert.AreEqual((byte)199, all[99]);
        Assert.AreEqual((byte)0, all[100]);
    }

    [TestMethod]
    public void Peek_FromAnOffset_CopiesWithoutRemoving()
    {
        var queue = new ByteQueue(16);
        queue.Enqueue(new byte[] { 10, 11, 12, 13 });
        var destination = new byte[8];

        var copied = queue.Peek(1, destination);

        Assert.AreEqual(3, copied);
        CollectionAssert.AreEqual(new byte[] { 11, 12, 13 }, destination[..3]);
        Assert.AreEqual(4, queue.Count);
    }

    [TestMethod]
    public void Discard_OnAnEmptyQueue_DoesNothing()
    {
        var queue = new ByteQueue(16);

        queue.Discard(0);

        Assert.AreEqual(0, queue.Count);
    }

    [TestMethod]
    public void ChangeSignal_Pulse_CompletesTheCurrentTaskOnly()
    {
        var signal = new ChangeSignal();
        var first = signal.Next;

        signal.Pulse();

        Assert.IsTrue(first.IsCompleted);
        Assert.IsFalse(signal.Next.IsCompleted);
    }

    [TestMethod]
    public void TcpLimits_Default_IsValidAndWaitsTwoMinutes()
    {
        TcpLimits.Default.Validate();

        Assert.AreEqual(TimeSpan.FromMinutes(2), TcpLimits.Default.EffectiveTimeWait);
        Assert.AreEqual(TimeSpan.FromSeconds(5), new TcpLimits(TimeWait: TimeSpan.FromSeconds(5)).EffectiveTimeWait);
    }

    [TestMethod]
    public void TcpLimits_AnyLimitOutOfRange_Throws()
    {
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(new TcpLimits(MaxConnections: 0).Validate);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(new TcpLimits(MaxPendingAccepts: 0).Validate);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(new TcpLimits(BufferBytes: 0).Validate);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(new TcpLimits(BufferBytes: 65536).Validate);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(new TcpLimits(TimeWait: TimeSpan.FromSeconds(-1)).Validate);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(new TcpLimits(MaxRetransmissions: 0).Validate);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(new TcpLimits(FinWait2Timeout: TimeSpan.FromSeconds(-1)).Validate);
    }

    [TestMethod]
    public void TcpLimits_Default_RetriesFifteenTimesAndWaitsSixtySecondsInFinWait2()
    {
        Assert.AreEqual(15, TcpLimits.Default.MaxRetransmissions);
        Assert.AreEqual(TimeSpan.FromSeconds(60), TcpLimits.Default.EffectiveFinWait2Timeout);
        Assert.AreEqual(TimeSpan.FromSeconds(5), new TcpLimits(FinWait2Timeout: TimeSpan.FromSeconds(5)).EffectiveFinWait2Timeout);
    }
}
