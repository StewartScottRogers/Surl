namespace Surl.Extended.Protocol.SignalR;

/// <summary>
/// The Long Polling transport: the hub's records wait here until a <c>GET</c> poll takes them, and the
/// client's half arrives by HTTP Post (TransportProtocols.md "Long Polling"; ADR-0119, decision 2,
/// amendment 1). It carries Text and Binary.
/// </summary>
/// <remarks>
/// <para>
/// It only queues its records, so the session never waits on the client and no end's write deadline
/// applies here.
/// </para>
/// <para>
/// So it bounds what it queues itself (ADR-0119, amendment 3): it refuses a record that would leave more
/// than <see cref="SignalRHubSession.MaxUnsentBytes"/> bytes no poll has taken, whoever sends it, a Ping
/// included, and every record after it; the session then ends the connection. A poll takes every record
/// queued, so the count starts again from nothing. A poll that is waiting has already got the next record,
/// however long, which is therefore not counted. The end's hub Close is queued on top of the bound. A
/// <c>DELETE</c> drops what is queued.
/// </para>
/// <para>
/// The one poll answer with a write deadline is the one whose records hold the hub Close of a
/// session ended for a limit (<see cref="SignalRPollResult.CarriesLimitClose"/>): it must be written
/// within one second of the moment its write begins, which may be after the violation, and past that the
/// connection is closed, never aborted (ADR-0006, section 5). Every other poll answer, the one carrying the
/// farewell or another hub Close included, has none. The farewell is queued at shutdown, which also cancels
/// the poll's request, so it is not sent.
/// </para>
/// </remarks>
/// <param name="posts">The client's posted payloads.</param>
/// <param name="timeProvider">The clock the poll timeout runs on.</param>
internal sealed class SignalRLongPollingTransport(SignalRPostedPayloads posts, TimeProvider timeProvider) : ISignalRHubTransport
{
    /// <summary>
    /// How long a poll waits for a record before it is answered <c>200</c> with no content (ADR-0119, decision 2, amendment 1).
    /// </summary>
    public static readonly TimeSpan PollTimeout = TimeSpan.FromSeconds(90);

    private readonly Lock gate = new();
    private readonly List<byte[]> queued = [];
    private TaskCompletionSource<bool>? poll;
    private bool isEnded;
    private bool queuesLimitClose;
    private bool refusesRecords;

    // The bytes of the records queued, the hub Close of the end not among them.
    private long queuedBytes;

    /// <inheritdoc/>
    public SemaphoreSlim WriteGate { get; } = new(1, 1);

    /// <inheritdoc/>
    public bool CarriesBinary => true;

    /// <inheritdoc/>
    public bool AppliesEndWriteDeadline => false;

    /// <inheritdoc/>
    public void Dispose() => WriteGate.Dispose();

    /// <inheritdoc/>
    public Task<SignalRTransportRead> ReadAsync(CancellationToken token) => posts.ReadAsync(token);

    /// <inheritdoc/>
    public Task<bool> TryWriteRecordAsync(byte[] record, bool isBinary, CancellationToken token) =>
        Task.FromResult(TryEnqueue(record));

    /// <inheritdoc/>
    public Task WriteEndAsync(SignalRSessionEnd end, byte[]? hubClose, bool isBinary, CancellationToken endDeadline, CancellationToken token)
    {
        posts.Close(end);
        lock (gate)
        {
            if (hubClose is not null)
            {
                queued.Add(hubClose);
                queuesLimitClose = end.IsAtLimit;
            }

            isEnded = true;
            poll?.TrySetResult(true);
        }

        return Task.CompletedTask;
    }

    /// <summary>
    /// A client's <c>DELETE</c>: the connection ends, and the poll waiting is completed with <c>204</c>.
    /// </summary>
    public void Delete()
    {
        posts.Close(SignalRSessionEnd.Silent("the client sent DELETE"));
        lock (gate)
        {
            DropQueued();
            isEnded = true;
            poll?.TrySetResult(true);
        }
    }

    /// <summary>
    /// Answers one poll: the records waiting, else the next record to be sent, else <c>200</c> with no content
    /// once <see cref="PollTimeout"/> passes; an older poll still waiting is completed with <c>204</c>.
    /// </summary>
    /// <param name="token">Cancelled when the poll's request goes away.</param>
    /// <returns>The poll's answer.</returns>
    public async Task<SignalRPollResult> PollAsync(CancellationToken token)
    {
        TaskCompletionSource<bool> mine = new(TaskCreationOptions.RunContinuationsAsynchronously);
        lock (gate)
        {
            poll?.TrySetResult(false);
            if (queued.Count > 0 || isEnded)
            {
                return Take();
            }

            poll = mine;
        }

        try
        {
            using var stopWaiting = CancellationTokenSource.CreateLinkedTokenSource(token);
            var timeout = Task.Delay(PollTimeout, timeProvider, stopWaiting.Token);
            var first = await Task.WhenAny(mine.Task, timeout);
            await stopWaiting.CancelAsync();
            if (first == timeout)
            {
                // Throws when the request went away instead of the timeout passing.
                await timeout;

                return new SignalRPollResult(200, []);
            }

            return await mine.Task ? TakeLocked() : new SignalRPollResult(204, []);
        }
        finally
        {
            lock (gate)
            {
                if (poll == mine)
                {
                    poll = null;
                }
            }
        }
    }

    // Queues the record unless the bytes no poll has taken would pass the bound. A waiting poll has
    // already got the first record queued, however long, so that one is not counted. Once one record is
    // refused every later one is, so no poll is given records with one missing between them.
    private bool TryEnqueue(byte[] record)
    {
        lock (gate)
        {
            var waitingPollsBytes = poll is null ? 0 : queued.Append(record).First().Length;
            refusesRecords |= queuedBytes + record.Length - waitingPollsBytes > SignalRHubSession.MaxUnsentBytes;
            if (refusesRecords)
            {
                return false;
            }

            queued.Add(record);
            queuedBytes += record.Length;
            poll?.TrySetResult(true);

            return true;
        }
    }

    private SignalRPollResult TakeLocked()
    {
        lock (gate)
        {
            return Take();
        }
    }

    // The caller holds the gate. Records waiting go out together; with none left, the poll of an ended connection is 204.
    private SignalRPollResult Take()
    {
        poll = null;
        if (queued.Count == 0)
        {
            return new SignalRPollResult(204, []);
        }

        var body = queued.SelectMany(record => record).ToArray();
        DropQueued();

        return new SignalRPollResult(200, body, queuesLimitClose);
    }

    // The caller holds the gate.
    private void DropQueued()
    {
        queued.Clear();
        queuedBytes = 0;
    }
}
