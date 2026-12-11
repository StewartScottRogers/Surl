namespace Surl.TunnelIp;

/// <summary>A signal that wakes every task waiting for the next change of a connection's state; a waiter re-checks what it waits for.</summary>
internal sealed class ChangeSignal
{
    private TaskCompletionSource next = NewSource();

    /// <summary>A task that completes at the next <see cref="Pulse"/>. Read it under the same lock that checks the state.</summary>
    internal Task Next => next.Task;

    /// <summary>Completes the current task and starts a new one.</summary>
    internal void Pulse()
    {
        var finished = next;
        next = NewSource();
        finished.TrySetResult();
    }

    private static TaskCompletionSource NewSource() => new(TaskCreationOptions.RunContinuationsAsynchronously);
}
