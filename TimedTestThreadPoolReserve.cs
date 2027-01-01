using System.Runtime.CompilerServices;

namespace Surl;

/// <summary>
/// Raises the thread pool's minimum so that tests with a <c>[Timeout]</c> never wait for the pool to add a thread (BL-3231, BL-3232). MSTest
/// runs such a test with <c>Task.Run(...).Wait(timeout)</c> on a parallel worker, which is itself a pool thread, and the test blocks the thread
/// it runs on while its own continuations need another. With one worker per processor and the default minimum of one thread per processor, every
/// thread can be blocked, the queued tests do not start, and a loaded machine adds threads too slowly for them to end in time.
/// Directory.Build.props compiles this file into every .UnitTests project.
/// </summary>
internal static class TimedTestThreadPoolReserve
{
    /// <summary>The worker that waits, the test body that waits, and the continuation the body waits for.</summary>
    private const int ThreadsPerParallelTest = 3;

    [ModuleInitializer]
    internal static void Reserve()
    {
        ThreadPool.GetMinThreads(out int workerThreads, out int completionPortThreads);
        ThreadPool.SetMinThreads(Math.Max(workerThreads, ThreadsPerParallelTest * Environment.ProcessorCount), completionPortThreads);
    }
}
