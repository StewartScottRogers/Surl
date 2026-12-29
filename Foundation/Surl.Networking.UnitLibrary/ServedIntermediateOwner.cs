using System.ComponentModel;
using System.Diagnostics;

namespace Surl.Networking;

/// <summary>
/// One <see cref="IntermediateStoreLeases"/> that serves an intermediate it, or another, added to the user's
/// intermediate store (ADR-0238). A process id is given out again after its process ends, so the process is
/// known by its id and its start time together.
/// </summary>
/// <param name="ProcessId">The id of the process it lives in.</param>
/// <param name="StartTicks">When that process started, in UTC ticks.</param>
/// <param name="LeasesId">Tells apart two <see cref="IntermediateStoreLeases"/> of one process; holds no space and no <c>/</c>.</param>
internal sealed record ServedIntermediateOwner(int ProcessId, long StartTicks, string LeasesId)
{
    /// <summary>A new owner in this process.</summary>
    /// <returns>An owner no other call returns.</returns>
    public static ServedIntermediateOwner ForThisProcess() =>
        new(Environment.ProcessId, ReadStartTicks(Environment.ProcessId), Guid.NewGuid().ToString("N"));

    /// <summary>Whether <paramref name="owner"/>'s process is still running; <see langword="true"/> when that cannot be told.</summary>
    /// <param name="owner">The owner to ask about.</param>
    /// <returns><see langword="false"/> only when its process has certainly ended.</returns>
    public static bool IsRunning(ServedIntermediateOwner owner) => IsRunning(owner, ReadStartTicks);

    /// <summary><see cref="IsRunning(ServedIntermediateOwner)"/> with the reading of a process's start time given.</summary>
    /// <param name="owner">The owner to ask about.</param>
    /// <param name="readStartTicks">When the process with an id started; throws as <see cref="Process"/> does.</param>
    /// <returns><see langword="false"/> only when its process has certainly ended.</returns>
    internal static bool IsRunning(ServedIntermediateOwner owner, Func<int, long> readStartTicks)
    {
        try
        {
            return readStartTicks(owner.ProcessId) == owner.StartTicks;
        }
        catch (ArgumentException)
        {
            // No process has the id.
            return false;
        }
        catch (InvalidOperationException)
        {
            // It ended while it was being asked.
            return false;
        }
        catch (Win32Exception)
        {
            // Another account's, or an elevated, process: it runs, or may.
            return true;
        }
    }

    private static long ReadStartTicks(int processId)
    {
        using var process = Process.GetProcessById(processId);
        return process.StartTime.ToUniversalTime().Ticks;
    }
}
