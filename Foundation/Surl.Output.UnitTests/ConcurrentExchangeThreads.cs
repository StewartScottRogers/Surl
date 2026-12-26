namespace Surl.Output;

/// <summary>
/// Runs one action for each of several exchanges, each on a thread of its own, none starting
/// until all of them are running, so their writes overlap.
/// </summary>
internal static class ConcurrentExchangeThreads
{
    public static async Task RunAsync(int exchanges, Action<int> writeExchange)
    {
        using var allStarted = new Barrier(exchanges);

        await Task.WhenAll(Enumerable.Range(1, exchanges).Select(id => Task.Factory.StartNew(
            () =>
            {
                allStarted.SignalAndWait();
                writeExchange(id);
            },
            CancellationToken.None,
            TaskCreationOptions.LongRunning,
            TaskScheduler.Default)));
    }
}
