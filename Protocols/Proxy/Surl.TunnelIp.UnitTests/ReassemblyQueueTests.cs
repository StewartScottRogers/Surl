namespace Surl.TunnelIp;

[TestClass]
public sealed class ReassemblyQueueTests
{
    private const uint Next = 1000;

    private static byte[] Bytes(int count, byte start = 0) => Enumerable.Range(0, count).Select(index => (byte)(start + index)).ToArray();

    private static byte[] TakeAll(ReassemblyQueue queue, uint receiveNext, out uint newNext)
    {
        var destination = new ByteQueue(65535);
        newNext = queue.TakeInOrder(receiveNext, destination);
        var bytes = new byte[destination.Count];
        destination.Dequeue(bytes);
        return bytes;
    }

    [TestMethod]
    public void Add_SeparateRuns_AreKeptSortedAndNothingIsTakenBeforeTheGapFills()
    {
        var queue = new ReassemblyQueue();

        queue.Add(Next, 100, Next + 20, Bytes(2, 20));
        queue.Add(Next, 100, Next + 10, Bytes(2, 10));
        var taken = TakeAll(queue, Next, out var newNext);

        Assert.AreEqual(2, queue.BlockCount);
        Assert.AreEqual(4, queue.Count);
        Assert.IsEmpty(taken);
        Assert.AreEqual(Next, newNext);
    }

    [TestMethod]
    public void Add_OverlappingAndAdjacentRuns_MergeIntoOne()
    {
        var queue = new ReassemblyQueue();
        queue.Add(Next, 100, Next + 10, Bytes(4, 10));
        queue.Add(Next, 100, Next + 20, Bytes(4, 20));

        queue.Add(Next, 100, Next + 14, Bytes(6, 14)); // adjacent to the first run and touching the second
        queue.Add(Next, 100, Next + 12, Bytes(4, 12)); // wholly inside

        Assert.AreEqual(1, queue.BlockCount);
        Assert.AreEqual(14, queue.Count);
        queue.Add(Next, 100, Next, Bytes(10));
        CollectionAssert.AreEqual(Bytes(24), TakeAll(queue, Next, out _).Take(24).ToArray());
    }

    [TestMethod]
    public void Add_PayloadPastTheWindow_IsCutAndOneStartingAtOrPastItIsIgnored()
    {
        var queue = new ReassemblyQueue();

        queue.Add(Next, 10, Next + 8, Bytes(6, 8));
        queue.Add(Next, 10, Next + 10, Bytes(1));
        queue.Add(Next, 10, Next + 30, Bytes(1));

        Assert.AreEqual(2, queue.Count);
    }

    [TestMethod]
    public void Add_AnEmptyPayload_HoldsNothing()
    {
        var queue = new ReassemblyQueue();

        queue.Add(Next, 10, Next + 4, []);

        Assert.AreEqual(0, queue.BlockCount);
    }

    [TestMethod]
    public void Add_MoreSeparateRunsThanTheLimit_DropsTheExtraButStillMergesIntoAHeldRun()
    {
        var queue = new ReassemblyQueue();
        for (var index = 0; index < ReassemblyQueue.MaximumBlocks + 5; index++)
        {
            queue.Add(Next, 1000, Next + (uint)(2 * index + 2), Bytes(1));
        }

        queue.Add(Next, 1000, Next + 3, Bytes(1)); // touches the run at 2 and the run at 4

        Assert.AreEqual(ReassemblyQueue.MaximumBlocks - 1, queue.BlockCount);
    }

    [TestMethod]
    public void TakeInOrder_AcrossSequenceNumberWrap_StillOrdersByDistance()
    {
        var queue = new ReassemblyQueue();
        var near = uint.MaxValue - 1;
        queue.Add(near, 100, unchecked(near + 4), Bytes(2, 4));

        var gap = TakeAll(queue, near, out var stillNear);
        queue.Add(near, 100, unchecked(near + 2), Bytes(2, 2));
        var taken = TakeAll(queue, unchecked(near + 2), out var newNext);

        Assert.IsEmpty(gap);
        Assert.AreEqual(near, stillNear);
        CollectionAssert.AreEqual(Bytes(4, 2), taken);
        Assert.AreEqual(unchecked(near + 6), newNext);
    }

    [TestMethod]
    public void TakeInOrder_RunsBehindTheNextByte_AreDroppedOrCutAtTheFront()
    {
        var queue = new ReassemblyQueue();
        queue.Add(Next, 100, Next + 2, Bytes(2, 2)); // ends before Next + 6
        queue.Add(Next, 100, Next + 5, Bytes(4, 5)); // starts before Next + 6, ends after it
        queue.Add(Next, 100, Next + 12, Bytes(2, 12)); // still ahead of what is taken

        var taken = TakeAll(queue, Next + 6, out var newNext);

        CollectionAssert.AreEqual(Bytes(3, 6), taken);
        Assert.AreEqual(Next + 9, newNext);
        Assert.AreEqual(1, queue.BlockCount);
    }
}
