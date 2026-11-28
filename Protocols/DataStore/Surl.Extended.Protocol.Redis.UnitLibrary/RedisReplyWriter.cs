using Surl.Protocol.Abstractions;

namespace Surl.Extended.Protocol.Redis;

/// <summary>
/// Writes one connection's bytes: the replies to its own commands, and the pub/sub messages other
/// connections publish to it (ADR-0106 decision 1), one write at a time so neither cuts into the
/// other. A message is written without the publisher waiting for it; once more than the limit of
/// a subscriber's messages are unsent, or a message cannot be written, the connection is closed
/// with no more bytes (ADR-0106 decision 6, Redis's <c>client-output-buffer-limit pubsub</c>).
/// Nothing follows <see cref="WriteLastReplyAsync"/>'s reply: a later message is dropped.
/// </summary>
internal sealed class RedisReplyWriter
{
    private readonly IConnection connection;
    private readonly long maxUnsentMessageBytes;
    private readonly SemaphoreSlim gate = new(1, 1);
    private readonly CancellationTokenSource closedByWriter = new();
    private readonly CancellationTokenSource closing;
    private long unsentMessageBytes;
    private volatile bool isLastReplyStarted;
    private bool takesNoMoreMessages; // Read and written only while holding the gate.

    /// <summary>Creates the writer of <paramref name="connection"/>.</summary>
    /// <param name="connection">The connection.</param>
    /// <param name="maxUnsentMessageBytes">The most bytes of messages unsent before the connection is closed.</param>
    /// <param name="exchangeCancellation">Ends the exchange.</param>
    public RedisReplyWriter(IConnection connection, long maxUnsentMessageBytes, CancellationToken exchangeCancellation)
    {
        this.connection = connection;
        this.maxUnsentMessageBytes = maxUnsentMessageBytes;
        closing = CancellationTokenSource.CreateLinkedTokenSource(exchangeCancellation, closedByWriter.Token);
    }

    /// <summary>
    /// Cancelled when the exchange ends or the writer closes the connection; every read and write uses it
    /// but <see cref="WriteLastReplyAsync"/>'s.
    /// </summary>
    public CancellationToken Token => closing.Token;

    /// <summary>Whether the writer closed the connection: too many unsent messages, or one could not be written.</summary>
    public bool IsClosedByWriter => closedByWriter.IsCancellationRequested;

    /// <summary>Writes <paramref name="bytes"/> after any write already under way.</summary>
    /// <param name="bytes">The bytes.</param>
    /// <returns>A task that completes when they are written.</returns>
    public async ValueTask WriteAsync(byte[] bytes)
    {
        await gate.WaitAsync(Token);
        try
        {
            await connection.WriteAsync(bytes, Token);
        }
        finally
        {
            gate.Release();
        }
    }

    /// <summary>Half-closes the connection after any write already under way.</summary>
    /// <returns>A task that completes when the connection is half-closed.</returns>
    public async ValueTask CompleteWritesAsync()
    {
        await gate.WaitAsync(Token);
        try
        {
            await connection.CompleteWritesAsync(Token);
        }
        finally
        {
            gate.Release();
        }
    }

    /// <summary>
    /// Writes <paramref name="bytes"/> after any write already under way, then half-closes the
    /// connection, so no message cuts in between and none is written after it.
    /// <paramref name="cutOff"/> takes the place of the exchange's token, so a reply being written
    /// when the exchange is cancelled for a limit keeps its time (ADR-0059). The writer closing the
    /// connection cuts it off too: too many unsent messages, or a message cut short.
    /// </summary>
    /// <param name="bytes">The connection's last reply.</param>
    /// <param name="cutOff">Ends the wait for the write under way, the write and the half-close.</param>
    /// <returns>A task that completes when the reply is written and the connection half-closed.</returns>
    public async ValueTask WriteLastReplyAsync(byte[] bytes, CancellationToken cutOff)
    {
        isLastReplyStarted = true;
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(cutOff, closedByWriter.Token);
        await gate.WaitAsync(cancellation.Token);
        try
        {
            takesNoMoreMessages = true;
            await connection.WriteAsync(bytes, cancellation.Token);

            // A TLS close_notify takes no token, so the wait for the half-close is cut off itself.
            await connection.CompleteWritesAsync(cancellation.Token).AsTask().WaitAsync(cancellation.Token);
        }
        finally
        {
            gate.Release();
        }
    }

    /// <summary>
    /// Starts writing the message <paramref name="bytes"/> without waiting for it, or closes the
    /// connection when that would leave more than the limit of messages unsent.
    /// </summary>
    /// <param name="bytes">The message's bytes.</param>
    public void Deliver(byte[] bytes)
    {
        if (Interlocked.Add(ref unsentMessageBytes, bytes.Length) > maxUnsentMessageBytes)
        {
            Interlocked.Add(ref unsentMessageBytes, -bytes.Length);
            Close();
            return;
        }

        _ = DeliverAsync(bytes);
    }

    private async Task DeliverAsync(byte[] bytes)
    {
        try
        {
            await gate.WaitAsync(Token);
            await WriteMessageAndReleaseGateAsync(bytes);
        }
        catch (OperationCanceledException)
        {
            // Cancelled while waiting for the gate, so nothing was written: a last reply under way
            // keeps its time.
            if (!isLastReplyStarted)
            {
                Close();
            }
        }
        finally
        {
            Interlocked.Add(ref unsentMessageBytes, -bytes.Length);
        }
    }

    // A message that cannot be written closes the connection before the gate is released, so a last
    // reply waiting for the gate writes nothing after a message cut short.
    private async Task WriteMessageAndReleaseGateAsync(byte[] bytes)
    {
        try
        {
            if (!takesNoMoreMessages)
            {
                await connection.WriteAsync(bytes, Token);
            }
        }
        catch (Exception exception) when (exception is OperationCanceledException or IOException or InvalidOperationException or ObjectDisposedException)
        {
            Close();
        }
        finally
        {
            gate.Release();
        }
    }

    private void Close() => closedByWriter.Cancel();
}
