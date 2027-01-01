namespace Surl.Extended.Protocol.WireGuard;

/// <summary>
/// The test flow is read by a test while the tunnel sends on its own threads (BL-2886): a list read as it grows lost a datagram or
/// threw, and a TCP-through-the-tunnel test then waited for a segment it had already skipped.
/// </summary>
[TestClass]
public sealed class ScriptedDatagramFlowTests
{
    // Each read copies the whole list, so the count bounds what the test can allocate: a few thousand is enough to grow the list many times.
    private const int DatagramCount = 2000;

    /// <remarks>
    /// The sender has a thread of its own and the reader yields when there is nothing new (BL-3231). With the sender queued on the thread
    /// pool it could wait behind every other test while the reader spun and allocated, and those tests then ran past their timeouts.
    /// </remarks>
    [TestMethod]
    [Timeout(60000)]
    public void Sent_ReadWhileAnotherThreadSends_TakesEveryDatagramOnceAndInOrder()
    {
        var flow = new ScriptedDatagramFlow([]);
        var sending = new Thread(() =>
        {
            for (int number = 0; number < DatagramCount; number++)
            {
                Assert.IsTrue(flow.SendAsync(BitConverter.GetBytes(number), CancellationToken.None).IsCompletedSuccessfully);
            }
        })
        {
            IsBackground = true,
        };
        sending.Start();

        List<int> taken = [];
        int consumed = 0;
        while (consumed < DatagramCount)
        {
            List<byte[]> sentSoFar = flow.Sent;
            if (sentSoFar.Count == consumed)
            {
                Thread.Yield();
            }

            taken.AddRange(sentSoFar.Skip(consumed).Select(datagram => BitConverter.ToInt32(datagram)));
            consumed = sentSoFar.Count;
        }

        sending.Join();
        CollectionAssert.AreEqual(Enumerable.Range(0, DatagramCount).ToList(), taken);
    }
}
