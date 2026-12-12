using System.Security.Cryptography;
using Surl.HttpServing;

namespace Surl.Protocol.Http;

/// <summary>
/// A request body that a <c>drop</c> fault rule with <c>after-received-bytes</c> cuts (ADR-0221 decision 9): the read
/// stops once <paramref name="limit"/> bytes have been handed to the consumer, those bytes are kept by it as received,
/// <paramref name="onCut"/> runs once, and the read ends as <see cref="HttpRequestBodyDiscardOutcome.Incomplete"/> with
/// <see cref="WasCut"/> set, so the answerer ends the exchange without an answer.
/// </summary>
/// <param name="inner">The body the HTTP version framed.</param>
/// <param name="limit">The bytes of body to let through, 0 or more.</param>
/// <param name="onCut">Notes and publishes the applied fault; called once, when the body is cut.</param>
internal sealed class ReceivedBytesCutBody(IHttpRequestBody inner, long limit, Action onCut) : IHttpRequestBody
{
    /// <summary>
    /// Whether the body was cut.
    /// </summary>
    public bool WasCut { get; private set; }

    /// <inheritdoc/>
    public bool IsAnnounced => inner.IsAnnounced;

    /// <inheritdoc/>
    public long? AnnouncedLength => inner.AnnouncedLength;

    /// <inheritdoc/>
    public bool IsReadable => inner.IsReadable;

    /// <inheritdoc/>
    public Task<HttpRequestBodyDiscardOutcome> DiscardAsync(IncrementalHash? bodyHash, CancellationToken cancellationToken) =>
        ReadAsync(null, bodyHash, cancellationToken);

    /// <inheritdoc/>
    public Task<HttpRequestBodyDiscardOutcome> CopyToAsync(Stream destination, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(destination);

        return ReadAsync(destination, null, cancellationToken);
    }

    private async Task<HttpRequestBodyDiscardOutcome> ReadAsync(Stream? destination, IncrementalHash? bodyHash, CancellationToken cancellationToken)
    {
        if (limit == 0 && inner.IsAnnounced)
        {
            return Cut();
        }

        try
        {
            return await inner.CopyToAsync(new CuttingStream(destination, bodyHash, limit), cancellationToken);
        }
        catch (ReceivedBytesReachedException)
        {
            return Cut();
        }
    }

    private HttpRequestBodyDiscardOutcome Cut()
    {
        if (!WasCut)
        {
            WasCut = true;
            onCut();
        }

        return HttpRequestBodyDiscardOutcome.Incomplete;
    }

    private sealed class ReceivedBytesReachedException : Exception;

    // Writes at most the limit to its destination and hash, then ends the read by throwing.
    private sealed class CuttingStream(Stream? destination, IncrementalHash? bodyHash, long limit) : Stream
    {
        private long written;

        public override bool CanRead => false;

        public override bool CanSeek => false;

        public override bool CanWrite => true;

        public override long Length => throw new NotSupportedException();

        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override void Flush()
        {
        }

        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        public override async ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
        {
            var kept = buffer[..(int)Math.Min(buffer.Length, limit - written)];
            bodyHash?.AppendData(kept.Span);
            if (destination is not null)
            {
                await destination.WriteAsync(kept, cancellationToken);
            }

            written += kept.Length;
            if (written >= limit)
            {
                throw new ReceivedBytesReachedException();
            }
        }
    }
}
