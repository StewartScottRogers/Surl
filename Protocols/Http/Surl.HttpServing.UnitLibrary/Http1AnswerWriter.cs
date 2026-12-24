using System.Globalization;
using System.Text;
using Surl.Content;
using Surl.HttpMessage;
using Surl.Protocol.Abstractions;

namespace Surl.HttpServing;

/// <summary>
/// Writes an <see cref="HttpAnswer"/> to an HTTP/1.x connection: the status line naming
/// HTTP/1.1, the answer's fields and the <c>Connection</c> field after them, then the body,
/// then a half-close and the lingering-close drain when the connection closes (ADR-0024;
/// ADR-0081, decision 8). It says whether the connection stays open for another request.
/// </summary>
internal sealed class Http1AnswerWriter
{
    /// <summary>
    /// How long a refusal - any response that closes the connection because of the request - or
    /// an answer that <see cref="HttpAnswer.AsksForWriteDeadline"/> may take to write before the
    /// server gives up on it (ADR-0006, section 5).
    /// </summary>
    public static readonly TimeSpan WriteDeadline = TimeSpan.FromSeconds(1);

    // The longest delay a CancellationTokenSource's timer takes, about 49.7 days.
    private static readonly TimeSpan LongestTimerDelay = TimeSpan.FromMilliseconds(uint.MaxValue - 1.0);

    private readonly IConnection connection;
    private readonly HttpUnreadRequestDrainer unreadRequestDrainer;
    private readonly ExchangeContext context;

    /// <summary>
    /// Creates a writer for one connection.
    /// </summary>
    /// <param name="connection">Where answers are written.</param>
    /// <param name="unreadRequestDrainer">Drains what the client still sends once the connection is half-closed.</param>
    /// <param name="context">The exchange: its clock, log and cancellation.</param>
    public Http1AnswerWriter(IConnection connection, HttpUnreadRequestDrainer unreadRequestDrainer, ExchangeContext context)
    {
        this.connection = connection;
        this.unreadRequestDrainer = unreadRequestDrainer;
        this.context = context;
    }

    /// <summary>
    /// Writes the answer to the request <paramref name="head"/> began. The connection stays
    /// open when the answer is no refusal, left no request body unread, and the request's
    /// version and <c>Connection</c> field keep it open (RFC 9112, section 9.3). An answer that
    /// <see cref="HttpAnswer.AsksForWriteDeadline"/> and is not written within
    /// <see cref="WriteDeadline"/>, or a streamed one whose end is not written by its
    /// <see cref="HttpAnswerBody.Streamed.EndWriteDueAt"/> instant, does not keep it open: the
    /// server gives up on it and leaves the close to the engine's dispose, never an abort.
    /// </summary>
    /// <param name="answer">The answer.</param>
    /// <param name="head">The head of the request answered.</param>
    /// <returns><see langword="true"/> when the connection stays open for another request.</returns>
    public async Task<bool> WriteAsync(HttpAnswer answer, HttpRequestHead head)
    {
        if (answer.DropsExchange)
        {
            connection.Abort();

            return false;
        }

        if (answer.IsRefusal)
        {
            return await WriteRefusalAsync(answer);
        }

        if (answer.Takeover is { } takeover)
        {
            await WriteTakeoverAsync(answer, takeover);

            return false;
        }

        return await WriteUnrefusedAnswerAsync(answer, head);
    }

    private async Task<bool> WriteUnrefusedAnswerAsync(HttpAnswer answer, HttpRequestHead head)
    {
        // A streamed body is chunked over HTTP/1.1; HTTP/1.0 has no chunked coding, so there the close ends it.
        var isStreamed = answer.Body is HttpAnswerBody.Streamed;
        var isChunked = isStreamed && head.Version.Minor >= 1;
        var keepsConnectionOpen = HttpConnectionPersistence.KeepsConnectionOpen(head) && !answer.LeavesRequestBodyUnread && isStreamed == isChunked;
        var responseHead = ResponseHead(answer, null)
            .AddField("Transfer-Encoding", isChunked ? "chunked" : null)
            .AddField("Connection", HttpConnectionPersistence.ConnectionFieldValue(keepsConnectionOpen, head.Version));
        Func<CancellationToken, Task<bool>> sendAsync =
            cancellationToken => TrySendAsync(answer, InterimResponsesFor(answer, head), responseHead, isChunked, keepsConnectionOpen, cancellationToken);
        var isSent = answer.AsksForWriteDeadline
            ? await TrySendWithinWriteDeadlineAsync(answer, sendAsync)
            : await sendAsync(context.CancellationToken);

        if (isSent && !keepsConnectionOpen)
        {
            await DrainBeforeCloseAsync(answer);
        }

        return isSent && keepsConnectionOpen;
    }

    // The head, the body and the response's end. False when the body could not be sent whole, and the
    // connection was aborted, or when the end was not written by the instant a streamed body named.
    private async Task<bool> TrySendAsync(HttpAnswer answer, IReadOnlyList<HttpInterimResponse> interimResponses, HttpResponseHead responseHead, bool isChunked, bool keepsConnectionOpen, CancellationToken cancellationToken)
    {
        foreach (var interim in interimResponses)
        {
            var interimHead = new HttpResponseHead(interim.Status);
            foreach (var field in interim.Fields)
            {
                interimHead.AddField(field.Key, field.Value);
            }

            await connection.WriteAsync(interimHead.ToBytes(), cancellationToken);
        }

        await connection.WriteAsync(responseHead.ToBytes(), cancellationToken);

        if (!await WriteBodyOrCutAsync(answer, isChunked, cancellationToken))
        {
            connection.Abort();

            return false;
        }

        if ((answer.Body as HttpAnswerBody.Streamed)?.EndWriteDueAt() is { } dueAt)
        {
            return await TryEndResponseByAsync(answer, dueAt, isChunked, keepsConnectionOpen, cancellationToken);
        }

        await EndResponseAsync(isChunked, keepsConnectionOpen, cancellationToken);

        return true;
    }

    // A server never sends a 1xx response to an HTTP/1.0 client (RFC 9110, section 15.2).
    private static IReadOnlyList<HttpInterimResponse> InterimResponsesFor(HttpAnswer answer, HttpRequestHead head) =>
        head.Version >= new Version(1, 1) ? answer.InterimResponses ?? [] : [];

    // What follows the body: a chunked one's last chunk - size 0, then the CRLF that ends the empty trailer
    // section (RFC 9112 section 7.1) - and, when the connection closes, the half-close.
    private async Task EndResponseAsync(bool isChunked, bool keepsConnectionOpen, CancellationToken cancellationToken)
    {
        if (isChunked)
        {
            await connection.WriteAsync(LastChunk, cancellationToken);
        }

        if (!keepsConnectionOpen)
        {
            await connection.CompleteWritesAsync(cancellationToken);
        }
    }

    // The end, given up at dueAt: nothing is written once it is reached, and the wait is cut off as well as
    // the write, which may not heed its token.
    private Task<bool> TryEndResponseByAsync(HttpAnswer answer, DateTimeOffset dueAt, bool isChunked, bool keepsConnectionOpen, CancellationToken cancellationToken)
    {
        // A reached instant leaves no time; one further off than a timer can wait is waited for that long.
        var ticksLeft = (dueAt - context.TimeProvider.GetUtcNow()).Ticks;
        var timeLeft = TimeSpan.FromTicks(Math.Clamp(ticksLeft, 0, LongestTimerDelay.Ticks));

        return TrySendWithinAsync(
            timeLeft,
            $"The end of the {answer.Status.Code} response was not written by its write deadline; the connection is closed without waiting for it.",
            async endToken =>
            {
                endToken.ThrowIfCancellationRequested();
                await EndResponseAsync(isChunked, keepsConnectionOpen, endToken).WaitAsync(endToken);

                return true;
            },
            cancellationToken);
    }

    /// <summary>
    /// Writes a refusal with <c>Connection: close</c>, and its body when it is
    /// <see cref="HttpAnswerBody.Bytes"/>, within <see cref="WriteDeadline"/>,
    /// and half-closes the connection; past the deadline the server gives up on it and leaves
    /// the close to the engine's dispose, never an abort (ADR-0006, section 5). Once the
    /// refusal is written, what the client still sends is drained (ADR-0024), unless the
    /// answer says <see cref="HttpAnswer.DrainsBeforeClose"/> is <see langword="false"/>.
    /// </summary>
    /// <param name="answer">The refusal.</param>
    /// <returns><see langword="false"/>: the connection never stays open after a refusal.</returns>
    public async Task<bool> WriteRefusalAsync(HttpAnswer answer)
    {
        if (await TrySendWithinWriteDeadlineAsync(answer, cancellationToken => SendRefusalAsync(answer, cancellationToken)))
        {
            await DrainBeforeCloseAsync(answer);
        }

        return false;
    }

    // The lingering close (ADR-0024), unless the answer leaves what follows unread (ADR-0108, decision 7).
    private async Task DrainBeforeCloseAsync(HttpAnswer answer)
    {
        if (answer.DrainsBeforeClose)
        {
            await unreadRequestDrainer.DrainAsync();
        }
    }

    // An upgrade (ADR-0084, decision 1): the head as the answer gives it, its own Connection
    // field included, then the takeover owns the connection; no body, drain or close follows.
    private async Task WriteTakeoverAsync(HttpAnswer answer, IHttpConnectionTakeover takeover)
    {
        await connection.WriteAsync(ResponseHead(answer, null).ToBytes(), context.CancellationToken);
        await takeover.TakeOverAsync(connection, unreadRequestDrainer.Reader, context.CancellationToken);
    }

    private async Task<bool> SendRefusalAsync(HttpAnswer answer, CancellationToken cancellationToken)
    {
        await connection.WriteAsync(ResponseHead(answer, "close").ToBytes(), cancellationToken);
        if (answer.Body is HttpAnswerBody.Bytes bytes)
        {
            await connection.WriteAsync(bytes.Content, cancellationToken);
        }

        await connection.CompleteWritesAsync(cancellationToken);

        return true;
    }

    // What sendAsync answers within WriteDeadline of now; false, and noted, past it.
    private Task<bool> TrySendWithinWriteDeadlineAsync(HttpAnswer answer, Func<CancellationToken, Task<bool>> sendAsync) =>
        TrySendWithinAsync(
            WriteDeadline,
            $"The {answer.Status.Code} was not written within its {WriteDeadline.TotalSeconds}-second write deadline; the connection is closed without it.",
            sendAsync,
            context.CancellationToken);

    // What sendAsync answers, given a token cancelled once timeLeft has passed on the exchange's clock, or with
    // cancellationToken; false, and missedNote logged, when the time passed first.
    private async Task<bool> TrySendWithinAsync(TimeSpan timeLeft, string missedNote, Func<CancellationToken, Task<bool>> sendAsync, CancellationToken cancellationToken)
    {
        using var deadline = new CancellationTokenSource(timeLeft, context.TimeProvider);
        using var deadlineOrCancelled = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, deadline.Token);
        try
        {
            return await sendAsync(deadlineOrCancelled.Token);
        }
        catch (OperationCanceledException) when (deadline.IsCancellationRequested && !cancellationToken.IsCancellationRequested)
        {
            context.Log.Note(missedNote);

            return false;
        }
    }

    private static HttpResponseHead ResponseHead(HttpAnswer answer, string? connectionFieldValue)
    {
        var head = new HttpResponseHead(answer.Status);
        foreach (var field in answer.Fields)
        {
            head.AddField(field.Key, field.Value);
        }

        return head.AddField("Connection", connectionFieldValue);
    }

    // False when a fault rule cut the body, or it could not be sent whole, and the connection must be aborted. A cut
    // body keeps the answer's framing: its Content-Length, or the chunks of a streamed body.
    private async Task<bool> WriteBodyOrCutAsync(HttpAnswer answer, bool isChunked, CancellationToken cancellationToken)
    {
        var body = answer.BodyCut?.Cutting(answer.Body) ?? answer.Body;
        try
        {
            return await WriteBodyAsync(body, isChunked, cancellationToken);
        }
        catch (HttpAnswerBodyCutException cut)
        {
            context.Log.Note($"{cut.Message} The connection was aborted.");

            return false;
        }
    }

    // False when the body could not be sent whole and the connection must be aborted.
    private async Task<bool> WriteBodyAsync(HttpAnswerBody body, bool isChunked, CancellationToken cancellationToken)
    {
        switch (body)
        {
            case HttpAnswerBody.ContentFile file:
                return await CopyFileAsync(HttpAnswerBody.ContentFileParts.Of(file), cancellationToken);
            case HttpAnswerBody.ContentFileParts parts:
                return await CopyFileAsync(parts, cancellationToken);
            case HttpAnswerBody.Bytes bytes:
                await connection.WriteAsync(bytes.Content, cancellationToken);
                break;
        }

        if (body is HttpAnswerBody.Streamed streamed)
        {
            await streamed.WriteAsync(isChunked ? WriteChunkAsync : connection.WriteAsync, cancellationToken);
        }

        return true;
    }

    // RFC 9112 section 7.1: each piece is one chunk - its size in hexadecimal, CRLF, the bytes, CRLF. An empty
    // piece is skipped, because a chunk of size 0 would end the body.
    private async ValueTask WriteChunkAsync(ReadOnlyMemory<byte> piece, CancellationToken cancellationToken)
    {
        if (piece.IsEmpty)
        {
            return;
        }

        await connection.WriteAsync(Encoding.ASCII.GetBytes(piece.Length.ToString("x", CultureInfo.InvariantCulture) + "\r\n"), cancellationToken);
        await connection.WriteAsync(piece, cancellationToken);
        await connection.WriteAsync(ChunkEnd, cancellationToken);
    }

    private static readonly byte[] ChunkEnd = "\r\n"u8.ToArray();

    private static readonly byte[] LastChunk = "0\r\n\r\n"u8.ToArray();

    // After the head the Content-Length is promised, so a file that shrinks or cannot be
    // read any more can only be answered by aborting the connection; a reset tells curl the
    // transfer failed. A failure of the connection itself is not the file's and is rethrown.
    private async Task<bool> CopyFileAsync(HttpAnswerBody.ContentFileParts parts, CancellationToken cancellationToken)
    {
        await using var body = new ChunkWriterStream(connection.WriteAsync);
        try
        {
            var copied = await parts.CopyToAsync(body, cancellationToken);
            if (copied < parts.FileByteCount)
            {
                context.Log.Note($"{parts.Mapping.Location} shrank to {copied} bytes while it was sent; the connection was aborted.");
            }

            return copied == parts.FileByteCount;
        }
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException && !body.HasFailedWrite)
        {
            context.Log.Note($"{parts.Mapping.Location} could not be read after the 200 head was sent ({failure.GetType().Name}: {failure.Message}); the connection was aborted.");

            return false;
        }
    }
}
