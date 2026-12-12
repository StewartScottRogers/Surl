using System.Globalization;
using Surl.HttpServing;

namespace Surl.Protocol.Http;

/// <summary>
/// The body of one <c>200</c> response to a stream path (ADR-0220 decisions 3 to 5 and 10): the <c>retry</c> head, then every
/// item from the resume index on, each handed to the writer as one piece so it is flushed when written. A finite stream, or one
/// that ended, finishes after its last item; an open one waits, on the injected clock and the exchange's cancellation, for the
/// next item and writes a keep-alive comment when the wait outlasts the stream's <c>keepalive_ms</c>. The reader's place is
/// given back when the body ends, however it ends.
/// </summary>
/// <param name="stream">The stream read.</param>
/// <param name="firstIndex">The index of the first item to send, from <see cref="ServerSentEventStream.ResumeIndex"/>.</param>
/// <param name="clock">The exchange's clock, which <c>pace_ms</c> and <c>keepalive_ms</c> use.</param>
/// <param name="readerPlace">The place this response holds among the instance's readers; disposed when the body ends.</param>
/// <param name="cutAfterBytes">When a fault rule cuts the stream, how many bytes of it are written first; null for no cut.</param>
/// <param name="onCut">Called once, just before the cut, so the fault rule's application is published.</param>
/// <param name="connection">The record of this response, updated as it writes and finished when it ends; null to keep none.</param>
/// <param name="onItemSent">Called with the bytes of each event, comment item or keep-alive written whole (the head's bytes in the first); null for none.</param>
internal sealed class ServerSentEventResponseBody(
    ServerSentEventStream stream,
    int firstIndex,
    TimeProvider clock,
    IDisposable readerPlace,
    long? cutAfterBytes,
    Action onCut,
    ServerSentEventConnection? connection = null,
    Action<long>? onItemSent = null)
{
    private static readonly byte[] KeepAlive = ": keep-alive\n\n"u8.ToArray();

    /// <summary>Writes the response's body; the producer of a <see cref="HttpAnswerBody.Streamed"/>.</summary>
    /// <param name="write">The writer the HTTP version gives, one flushed piece a call.</param>
    /// <param name="cancellationToken">The exchange's cancellation.</param>
    /// <returns>A task that completes when the stream is finished for this reader.</returns>
    /// <exception cref="IOException">A fault rule cut the stream.</exception>
    public async Task WriteAsync(HttpAnswerChunkWriter write, CancellationToken cancellationToken)
    {
        var finalState = ServerSentEventConnectionState.Dropped;
        try
        {
            using (readerPlace)
            {
                var sent = new SentBytes(write, cutAfterBytes, onCut, connection, onItemSent);
                await sent.SendAsync(System.Text.Encoding.UTF8.GetBytes(stream.RetryHeadText()), isItem: false, cancellationToken);
                await SendItemsAsync(sent, cancellationToken);
                finalState = stream.Ended ? ServerSentEventConnectionState.Ended : ServerSentEventConnectionState.Finished;
            }
        }
        finally
        {
            connection?.Finish(finalState);
        }
    }

    // The items held when the response began are replayed, paced; later ones are sent when they come.
    private async Task SendItemsAsync(SentBytes sent, CancellationToken cancellationToken)
    {
        var replayEnd = stream.ItemCount;
        var index = firstIndex;
        while (true)
        {
            if (index > firstIndex && index < replayEnd && stream.PaceMilliseconds > 0)
            {
                await Task.Delay(TimeSpan.FromMilliseconds(stream.PaceMilliseconds), clock, cancellationToken);
            }

            var (item, keepAliveDue) = await WaitForItemAsync(index, cancellationToken);
            if (keepAliveDue)
            {
                await sent.SendAsync(KeepAlive, isItem: true, cancellationToken);
            }
            else if (item is null)
            {
                return;
            }
            else
            {
                await sent.SendAsync(item.ToBytes(), isItem: true, cancellationToken);
                index++;
            }
        }
    }

    // The item at the index, null when none will come, or that the keep-alive time passed with none.
    private async Task<(ServerSentEvent? Item, bool KeepAliveDue)> WaitForItemAsync(int index, CancellationToken cancellationToken)
    {
        if (stream.KeepAliveMilliseconds == 0)
        {
            return (await stream.WaitForItemAsync(index, cancellationToken), false);
        }

        using var keepAliveTime = new CancellationTokenSource(TimeSpan.FromMilliseconds(stream.KeepAliveMilliseconds), clock);
        using var either = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, keepAliveTime.Token);
        try
        {
            return (await stream.WaitForItemAsync(index, either.Token), false);
        }
        catch (OperationCanceledException) when (keepAliveTime.IsCancellationRequested && !cancellationToken.IsCancellationRequested)
        {
            return (null, true);
        }
    }

    // Hands pieces to the writer, counting the bytes of the stream, and cuts it when a fault rule says so: the pieces up to
    // the count are written, the last of them cut short, then the write fails as on a connection a fault dropped.
    private sealed class SentBytes(
        HttpAnswerChunkWriter write, long? cutAfterBytes, Action onCut, ServerSentEventConnection? connection, Action<long>? onItemSent)
    {
        private long sent;
        private long headBytes;

        public async ValueTask SendAsync(ReadOnlyMemory<byte> piece, bool isItem, CancellationToken cancellationToken)
        {
            if (cutAfterBytes is { } limit && sent + piece.Length > limit)
            {
                var partial = piece[..(int)(limit - sent)];
                await write(partial, cancellationToken);
                connection?.AddBytes(partial.Length);
                onCut();

                throw new IOException(string.Create(CultureInfo.InvariantCulture, $"The stream was cut by a fault rule after {limit} bytes."));
            }

            await write(piece, cancellationToken);
            sent += piece.Length;
            connection?.AddBytes(piece.Length);
            if (!isItem)
            {
                headBytes = piece.Length;

                return;
            }

            connection?.AddEvent();
            onItemSent?.Invoke(piece.Length + headBytes);
            headBytes = 0;
        }
    }
}
