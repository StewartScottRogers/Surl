using System.Runtime.CompilerServices;

namespace Surl.Extended.Protocol.WireGuard;

/// <summary>
/// Raises the thread pool's minimum so that tests with a <c>[Timeout]</c> never wait for the pool to add a thread (BL-3231). MSTest runs such
/// a test with <c>Task.Run(...).Wait(timeout)</c> on a parallel worker, which is itself a pool thread, and the test blocks the thread it runs on
/// while its own continuations need another. With one worker per processor and the default minimum of one thread per processor, every thread
/// was blocked, the queued tests did not start, and a loaded machine added threads too slowly for them to end within ten seconds.
/// </summary>
internal static class TimedTestThreadPoolReserve
{
    /// <summary>The worker that waits, the test body that waits, and the continuation the body waits for.</summary>
    private const int ThreadsPerParallelTest = 3;

    [ModuleInitializer]
    internal static void Reserve()
    {
        ThreadPool.GetMinThreads(out _, out int completionPortThreads);
        ThreadPool.SetMinThreads(ThreadsPerParallelTest * Environment.ProcessorCount, completionPortThreads);
    }
}
