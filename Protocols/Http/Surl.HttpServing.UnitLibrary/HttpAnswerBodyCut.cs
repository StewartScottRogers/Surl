namespace Surl.HttpServing;

/// <summary>
/// A fault rule's cut of one response body (ADR-0141, amendment 6): the body bytes up to
/// <paramref name="afterBytes"/> are written and the response then fails, so HTTP/1.x aborts the connection and HTTP/2
/// and HTTP/3 reset the request's stream. The count is of body bytes alone, never of the head or a version's framing.
/// A body of that many bytes or fewer is sent whole, and nothing is cut.
/// </summary>
/// <param name="afterBytes">How many body bytes are written before the cut; 1 or more.</param>
/// <param name="onCut">Called once, when the cut is made, so the rule's application is published.</param>
public sealed class HttpAnswerBodyCut(long afterBytes, Action onCut)
{
    /// <summary>How many body bytes are written before the cut.</summary>
    public long AfterBytes { get; } = afterBytes;

    /// <summary>Says the cut was made, for a sender that cuts the body itself rather than through <see cref="Cutting"/>.</summary>
    public void Publish() => onCut();

    /// <summary>
    /// <paramref name="body"/> as it is to be sent: itself when its length is known to be no more than
    /// <see cref="AfterBytes"/>, else a streamed body that writes it as far as the cut and then throws
    /// <see cref="HttpAnswerBodyCutException"/>. The answer's fields, its <c>Content-Length</c> among them, stay.
    /// </summary>
    /// <param name="body">The answer's body.</param>
    /// <returns>The body to send.</returns>
    public HttpAnswerBody Cutting(HttpAnswerBody body)
    {
        ArgumentNullException.ThrowIfNull(body);

        return body switch
        {
            HttpAnswerBody.Bytes bytes => CuttingPast(bytes.Content.Length, body, (write, token) => write(bytes.Content, token).AsTask()),
            HttpAnswerBody.ContentFile file => CuttingFile(HttpAnswerBody.ContentFileParts.Of(file), body),
            HttpAnswerBody.ContentFileParts parts => CuttingFile(parts, body),
            HttpAnswerBody.Streamed streamed => Cut(streamed.WriteAsync) with { EndWriteDueAt = streamed.EndWriteDueAt },
            _ => body,
        };
    }

    private HttpAnswerBody CuttingFile(HttpAnswerBody.ContentFileParts parts, HttpAnswerBody body) =>
        CuttingPast(parts.Length, body, async (write, token) =>
        {
            // Not disposed: the stream holds nothing of its own.
            var copied = await parts.CopyToAsync(new ChunkWriterStream(write), token);

            // Reached only when the file shrank short of the cut: a copy that got that far has thrown at it.
            throw new HttpAnswerBodyCutException($"{parts.Mapping.Location} shrank to {copied} bytes while it was sent.");
        });

    private HttpAnswerBody CuttingPast(long length, HttpAnswerBody body, Func<HttpAnswerChunkWriter, CancellationToken, Task> write) =>
        length > AfterBytes ? Cut(write) : body;

    private HttpAnswerBody.Streamed Cut(Func<HttpAnswerChunkWriter, CancellationToken, Task> write) =>
        new((destination, cancellationToken) =>
        {
            var sent = 0L;

            return write(
                async (piece, token) =>
                {
                    if (sent + piece.Length > AfterBytes)
                    {
                        await destination(piece[..(int)(AfterBytes - sent)], token);
                        Publish();

                        throw new HttpAnswerBodyCutException($"The response was cut by a fault rule after {AfterBytes} body bytes.");
                    }

                    sent += piece.Length;
                    await destination(piece, token);
                },
                cancellationToken);
        });
}
