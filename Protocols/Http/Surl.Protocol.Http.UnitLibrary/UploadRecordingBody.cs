using System.Security.Cryptography;
using Surl.HttpServing;

namespace Surl.Protocol.Http;

/// <summary>
/// A request body that is read by its real consumer and, at the same time, recorded: the draft's optimistic upload creation
/// (<c>Upload-Complete: ?1</c>, ADR-0221 decision 6, as BL-2887 builds it) keeps the bytes that arrive so a body cut part
/// way leaves a resumable upload behind.
/// </summary>
/// <param name="inner">The body the HTTP version framed.</param>
/// <param name="limit">The most bytes to record; a body past it is read in full and marked <see cref="IsTruncated"/>.</param>
internal sealed class UploadRecordingBody(IHttpRequestBody inner, int limit) : IHttpRequestBody
{
    /// <summary>
    /// The bytes read so far through <see cref="CopyToAsync"/>, up to the limit.
    /// </summary>
    public byte[] Received { get; private set; } = [];

    /// <summary>
    /// Whether the body went past the limit, so <see cref="Received"/> is not all of it.
    /// </summary>
    public bool IsTruncated { get; private set; }

    /// <summary>
    /// How the read ended, or <see langword="null"/> when the body was never copied.
    /// </summary>
    public HttpRequestBodyDiscardOutcome? Outcome { get; private set; }

    /// <summary>
    /// Whether a <c>drop</c> fault rule with <c>after-received-bytes</c> cut the body.
    /// </summary>
    public bool WasCutByFault => inner is ReceivedBytesCutBody { WasCut: true };

    /// <inheritdoc/>
    public bool IsAnnounced => inner.IsAnnounced;

    /// <inheritdoc/>
    public long? AnnouncedLength => inner.AnnouncedLength;

    /// <inheritdoc/>
    public bool IsReadable => inner.IsReadable;

    /// <inheritdoc/>
    public Task<HttpRequestBodyDiscardOutcome> DiscardAsync(IncrementalHash? bodyHash, CancellationToken cancellationToken) =>
        inner.DiscardAsync(bodyHash, cancellationToken);

    /// <inheritdoc/>
    public async Task<HttpRequestBodyDiscardOutcome> CopyToAsync(Stream destination, CancellationToken cancellationToken)
    {
        await using var capture = new CappedCaptureStream(limit, destination);
        var outcome = await inner.CopyToAsync(capture, cancellationToken);
        Received = capture.Content();
        IsTruncated = capture.IsTruncated;
        Outcome = outcome;

        return outcome;
    }
}
