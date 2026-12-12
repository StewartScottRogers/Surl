namespace Surl.Extended.Protocol.WireGuard;

/// <summary>
/// The test flow is read by a test while the tunnel sends on its own threads (BL-2886): a list read as it grows lost a datagram or
/// threw, and a TCP-through-the-tunnel test then waited for a segment it had already skipped.
/// </summary>
[TestClass]
public sealed class ScriptedDatagramFlowTests
{
    private const int DatagramCount = 20000;

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    [Timeout(60000)]
    public async Task Sent_ReadWhileAnotherThreadSends_TakesEveryDatagramOnceAndInOrder()
    {
        var flow = new ScriptedDatagramFlow([]);
        var sending = Task.Run(
            async () =>
            {
                for (int number = 0; number < DatagramCount; number++)
                {
                    await flow.SendAsync(BitConverter.GetBytes(number), CancellationToken.None);
                }
            },
            TestContext.CancellationToken);

        List<int> taken = [];
        int consumed = 0;
        while (consumed < DatagramCount)
        {
            List<byte[]> sentSoFar = flow.Sent;
            taken.AddRange(sentSoFar.Skip(consumed).Select(datagram => BitConverter.ToInt32(datagram)));
            consumed = sentSoFar.Count;
        }

        await sending;
        CollectionAssert.AreEqual(Enumerable.Range(0, DatagramCount).ToList(), taken);
    }
}
