using System.Buffers.Binary;

namespace Surl.TlsSrp;

/// <summary>
/// Reads TLS 1.2 records from a stream (RFC 5246 section 6.2): plaintext until
/// <see cref="ChangeProtection"/> is called after the peer's <c>ChangeCipherSpec</c>, then through
/// that protection. It enforces the record length limits and refuses an unknown content type. What has
/// arrived of a record is kept between calls, so a read cancelled inside one loses nothing.
/// </summary>
/// <param name="stream">The connection's byte stream.</param>
public sealed class TlsRecordReader(Stream stream)
{
    private readonly byte[] header = new byte[TlsRecordFormat.HeaderLength];
    private TlsCbcRecordProtection? protection;

    // The fragment being read once its header is whole, and how much of it, or of the header before that, has arrived.
    private byte[]? fragment;
    private int filled;

    /// <summary>Whether records are read through a protection yet.</summary>
    public bool IsProtected => protection is not null;

    /// <summary>Reads every following record through <paramref name="readProtection"/>.</summary>
    /// <param name="readProtection">The peer's write protection, its sequence number at zero.</param>
    public void ChangeProtection(TlsCbcRecordProtection readProtection)
    {
        ArgumentNullException.ThrowIfNull(readProtection);
        protection = readProtection;
    }

    /// <summary>Reads one record.</summary>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The record, or <see langword="null"/> when the stream ends between records.</returns>
    /// <exception cref="EndOfStreamException">The stream ends inside a record.</exception>
    /// <exception cref="TlsAlertException">
    /// <see cref="TlsAlertDescription.UnexpectedMessage"/> for an unknown content type,
    /// <see cref="TlsAlertDescription.RecordOverflow"/> for a record over its limit, and whatever
    /// <see cref="TlsCbcRecordProtection.Unprotect"/> refuses.
    /// </exception>
    public async Task<TlsRecord?> ReadAsync(CancellationToken cancellationToken)
    {
        if (fragment is null)
        {
            await FillAsync(header, cancellationToken).ConfigureAwait(false);
            if (filled == 0)
            {
                return null;
            }

            fragment = StartFragment();
        }

        await FillAsync(fragment, cancellationToken).ConfigureAwait(false);
        if (filled < fragment.Length)
        {
            throw new EndOfStreamException("The stream ended inside a record.");
        }

        var whole = fragment;
        fragment = null;
        filled = 0;
        var contentType = (TlsContentType)header[0];
        var version = BinaryPrimitives.ReadUInt16BigEndian(header.AsSpan(1));
        var plaintext = protection is null ? whole : protection.Unprotect(contentType, version, whole);
        return new TlsRecord(contentType, version, plaintext);
    }

    // Fills the buffer from where the last call left off, stopping early only at the stream's end.
    private async Task FillAsync(byte[] buffer, CancellationToken cancellationToken)
    {
        int read;
        while (filled < buffer.Length
            && (read = await stream.ReadAsync(buffer.AsMemory(filled), cancellationToken).ConfigureAwait(false)) > 0)
        {
            filled += read;
        }
    }

    private byte[] StartFragment()
    {
        if (filled < header.Length)
        {
            throw new EndOfStreamException($"The stream ended {filled} bytes into a record header.");
        }

        _ = ReadContentType(header[0]);
        var started = new byte[ReadLength(header)];
        filled = 0;
        return started;
    }
    private static TlsContentType ReadContentType(byte value)
    {
        if (value is < (byte)TlsContentType.ChangeCipherSpec or > (byte)TlsContentType.ApplicationData)
        {
            throw new TlsAlertException(TlsAlertDescription.UnexpectedMessage, $"A record has the unknown content type {value}.");
        }

        return (TlsContentType)value;
    }

    private int ReadLength(byte[] header)
    {
        int length = BinaryPrimitives.ReadUInt16BigEndian(header.AsSpan(3));
        var limit = protection is null ? TlsRecordFormat.MaxPlaintextLength : TlsRecordFormat.MaxCiphertextLength;
        if (length > limit)
        {
            throw new TlsAlertException(
                TlsAlertDescription.RecordOverflow, $"A record of {length} bytes is over the limit of {limit}.");
        }

        return length;
    }
}
