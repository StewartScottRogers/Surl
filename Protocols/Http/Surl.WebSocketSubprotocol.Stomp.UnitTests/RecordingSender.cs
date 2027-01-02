using Surl.WebSocket;

namespace Surl.WebSocketSubprotocol.Stomp;

/// <summary>
/// A hand-written <see cref="IWebSocketMessageSender"/>: it keeps what the session sends and the close it decides, checking the
/// close as the real exchange does (a code allowed on the wire, a reason of at most 123 bytes), and can hold a send until released
/// or fail it.
/// </summary>
internal sealed class RecordingSender : IWebSocketMessageSender
{
    private readonly Lock gate = new();
    private readonly List<string> sent = [];
    private readonly SemaphoreSlim sentSignal = new(0);
    private readonly TaskCompletionSource closed = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private TaskCompletionSource? hold;
    private TaskCompletionSource? holdEntered;
    private TaskCompletionSource? releaseHeld;

    public IReadOnlyList<string> Sent
    {
        get
        {
            lock (gate)
            {
                return [.. sent];
            }
        }
    }

    public (ushort Code, string Reason)? ClosedWith { get; private set; }

    public Exception? FailSendsWith { get; set; }

    // Makes the next send wait until ReleaseHeldSend is called.
    public void HoldNextSend()
    {
        holdEntered = new(TaskCreationOptions.RunContinuationsAsynchronously);
        hold = releaseHeld = new(TaskCreationOptions.RunContinuationsAsynchronously);
    }

    public Task SendHeldAsync() => holdEntered!.Task;

    public void ReleaseHeldSend() => releaseHeld!.SetResult();

    public void FailHeldSend(Exception failure) => releaseHeld!.SetException(failure);

    public void ForgetSent()
    {
        lock (gate)
        {
            sent.Clear();
        }

        while (sentSignal.Wait(0))
        {
        }
    }

    // Waits until the session has sent <paramref name="count"/> more messages than it had when last asked.
    public async Task WaitForSentAsync(int count, CancellationToken cancellationToken)
    {
        for (var index = 0; index < count; index++)
        {
            await sentSignal.WaitAsync(cancellationToken);
        }
    }

    // Waits until the session has decided the close. A send made on the session's own task is seen before the close that
    // follows it, so a test waits for this before it reads ClosedWith.
    public Task WaitForCloseAsync(CancellationToken cancellationToken) => closed.Task.WaitAsync(cancellationToken);

    public async Task<WebSocketSendOutcome> SendTextAsync(string text)
    {
        if (FailSendsWith is { } failure)
        {
            throw failure;
        }

        if (hold is { } held)
        {
            hold = null;
            holdEntered!.SetResult();
            await held.Task;
        }

        // As the real exchange: once a close is decided, nothing more is written.
        if (ClosedWith is not null)
        {
            return WebSocketSendOutcome.NotTakenWhole;
        }

        lock (gate)
        {
            sent.Add(text);
        }

        sentSignal.Release();

        return WebSocketSendOutcome.TakenWhole;
    }

    public void Close(ushort closeCode, string reason)
    {
        _ = WebSocketFrameEncoder.EncodeClose(closeCode, reason);
        ClosedWith ??= (closeCode, reason);
        closed.TrySetResult();
    }
}
