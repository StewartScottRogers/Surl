namespace Surl.Protocol.Http;

/// <summary>
/// One named event stream of an instance (ADR-0220 decisions 4 and 5): its items, whether it is held open after them, whether
/// it has ended, where a reader resumes after a <c>Last-Event-ID</c>, and a wait for the item at an index. Safe for use from
/// many connections.
/// </summary>
public sealed class ServerSentEventStream
{
    private readonly object gate = new();
    private readonly List<ServerSentEvent> items;
    private TaskCompletionSource changed = NewSignal();
    private bool ended;
    private int readerCount;

    internal ServerSentEventStream(
        string path,
        ServerSentEventFile file,
        bool open,
        int paceMilliseconds = 0,
        int keepAliveMilliseconds = 0,
        int? retryMilliseconds = null,
        bool keepOnReset = false)
    {
        Path = path;
        Open = open;
        RetryMilliseconds = retryMilliseconds ?? file.RetryMilliseconds;
        PaceMilliseconds = paceMilliseconds;
        KeepAliveMilliseconds = keepAliveMilliseconds;
        KeepOnReset = keepOnReset;
        StartItems = file.Items;
        items = [.. file.Items];
    }

    /// <summary>Whether a reset keeps the stream, returned to its start state (<c>keep_on_reset</c>).</summary>
    public bool KeepOnReset { get; }

    /// <summary>The items the stream started with, before any <see cref="Append"/>.</summary>
    internal IReadOnlyList<ServerSentEvent> StartItems { get; }

    /// <summary>How many responses are reading the stream now.</summary>
    public int ReaderCount => Volatile.Read(ref readerCount);

    /// <summary>Counts one more response reading the stream.</summary>
    public void EnterReader() => Interlocked.Increment(ref readerCount);

    /// <summary>Counts one response fewer reading the stream.</summary>
    public void LeaveReader() => Interlocked.Decrement(ref readerCount);

    /// <summary>The stream as it is now, to put back with <see cref="ServerSentEventStreams.TakeSnapshot"/>'s restore.</summary>
    /// <returns>The items held and whether the stream ended.</returns>
    internal (IReadOnlyList<ServerSentEvent> Items, bool Ended) TakeState()
    {
        lock (gate)
        {
            return ([.. items], ended);
        }
    }

    /// <summary>Puts items and the ended flag back, as a restore does into a stream just made.</summary>
    internal void SetState(IReadOnlyList<ServerSentEvent> heldItems, bool wasEnded)
    {
        lock (gate)
        {
            items.Clear();
            items.AddRange(heldItems);
            ended = wasEnded;
        }
    }

    /// <summary>The request path the stream answers.</summary>
    public string Path { get; }

    /// <summary>Whether a response stays open for events appended after the ones held; false for a finite stream.</summary>
    public bool Open { get; }

    /// <summary>The <c>retry</c> written at the head of each response; null for none.</summary>
    public int? RetryMilliseconds { get; }

    /// <summary>The text written once at the head of each response: <c>retry: &lt;ms&gt;</c> and a blank line; empty with no retry.</summary>
    /// <returns>The text.</returns>
    public string RetryHeadText() => RetryMilliseconds is { } retry ? FormattableString.Invariant($"retry: {retry}\n\n") : string.Empty;

    /// <summary>How long a response waits on the clock between the events it replays; 0 for no wait (ADR-0220 decision 7, <c>pace_ms</c>).</summary>
    public int PaceMilliseconds { get; }

    /// <summary>How long an open stream may sit with nothing written before a response writes a keep-alive comment; 0 for none (<c>keepalive_ms</c>).</summary>
    public int KeepAliveMilliseconds { get; }

    /// <summary>How many items the stream holds now.</summary>
    public int ItemCount
    {
        get
        {
            lock (gate)
            {
                return items.Count;
            }
        }
    }

    /// <summary>Whether <see cref="End"/> was called.</summary>
    public bool Ended
    {
        get
        {
            lock (gate)
            {
                return ended;
            }
        }
    }

    /// <summary>The items held now, in order.</summary>
    public IReadOnlyList<ServerSentEvent> Items
    {
        get
        {
            lock (gate)
            {
                return [.. items];
            }
        }
    }

    /// <summary>
    /// Where a response resumes: the index after the newest event whose <c>id</c> is the one given; 0 (the first item) for an
    /// unknown, empty or absent id (ADR-0220 decision 5).
    /// </summary>
    /// <param name="lastEventId">The request's <c>Last-Event-ID</c>, or null.</param>
    /// <returns>The index of the first item to send.</returns>
    public int ResumeIndex(string? lastEventId)
    {
        if (string.IsNullOrEmpty(lastEventId))
        {
            return 0;
        }

        lock (gate)
        {
            var index = items.FindLastIndex(item => item.Id == lastEventId);
            return index + 1;
        }
    }

    /// <summary>How a request's <c>Last-Event-ID</c> places a response: where it starts and how it began (ADR-0220 decision 5).</summary>
    /// <param name="lastEventId">The request's <c>Last-Event-ID</c>, or null.</param>
    /// <returns>The index of the first item to send, and whether the reader is new, resumed or restarted.</returns>
    public (int Index, ServerSentEventResume Resume) ResumeFrom(string? lastEventId)
    {
        if (string.IsNullOrEmpty(lastEventId))
        {
            return (0, ServerSentEventResume.Fresh);
        }

        var index = ResumeIndex(lastEventId);

        return (index, index == 0 ? ServerSentEventResume.Restarted : ServerSentEventResume.AfterEvent);
    }

    /// <summary>Appends an item and hands it to every reader waiting for it.</summary>
    /// <param name="item">The event or comment item.</param>
    /// <exception cref="InvalidOperationException">The stream has ended or holds the most items.</exception>
    public void Append(ServerSentEvent item)
    {
        ArgumentNullException.ThrowIfNull(item);
        TaskCompletionSource signal;
        lock (gate)
        {
            if (ended)
            {
                throw new InvalidOperationException("The stream has ended.");
            }

            if (items.Count >= ServerSentEventFile.MaxItems)
            {
                throw new InvalidOperationException($"The stream already holds {ServerSentEventFile.MaxItems} items.");
            }

            items.Add(item);
            signal = Replace();
        }

        signal.SetResult();
    }

    /// <summary>Ends the stream: every reader waiting is finished, and no item can be appended.</summary>
    public void End()
    {
        TaskCompletionSource signal;
        lock (gate)
        {
            ended = true;
            signal = Replace();
        }

        signal.SetResult();
    }

    /// <summary>
    /// Waits for the item at an index. Returns it at once when it exists; null when it does not and none will come (a finite
    /// stream, or one that ended).
    /// </summary>
    /// <param name="index">The index of the item wanted.</param>
    /// <param name="cancellationToken">Cancels the wait.</param>
    /// <returns>The item, or null at the end of the stream.</returns>
    /// <exception cref="OperationCanceledException">The wait was cancelled.</exception>
    public async ValueTask<ServerSentEvent?> WaitForItemAsync(int index, CancellationToken cancellationToken)
    {
        while (true)
        {
            Task signal;
            lock (gate)
            {
                if (index < items.Count)
                {
                    return items[index];
                }

                if (!Open || ended)
                {
                    return null;
                }

                signal = changed.Task;
            }

            await signal.WaitAsync(cancellationToken).ConfigureAwait(false);
        }
    }

    private static TaskCompletionSource NewSignal() => new(TaskCreationOptions.RunContinuationsAsynchronously);

    private TaskCompletionSource Replace()
    {
        var old = changed;
        changed = NewSignal();
        return old;
    }
}
