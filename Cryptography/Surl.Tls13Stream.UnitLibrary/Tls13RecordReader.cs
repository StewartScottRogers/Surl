using System.Buffers.Binary;
using Surl.Tls13;

namespace Surl.Tls13Stream;

/// <summary>
/// Reads whole TLS records (RFC 8446 section 5.1) from a transport, first from the bytes the caller
/// had already read, then from the transport itself. What has arrived of a record is kept between calls,
/// so a read that is cancelled inside one loses nothing and the next carries on with it.
/// </summary>
internal sealed class Tls13RecordReader(Stream transport, ReadOnlyMemory<byte> alreadyRead)
{
    internal const int HeaderLength = 5;
    internal const int MaximumFragmentLength = (1 << 14) + 256;

    private readonly byte[] header = new byte[HeaderLength];
    private ReadOnlyMemory<byte> pending = alreadyRead;

    // The record being read once its header is whole, and how much of it, or of the header before that, has arrived.
    private byte[]? record;
    private int filled;

    /// <summary>Reads one record, header included.</summary>
    /// <returns>The record, or null when the transport ended between two records.</returns>
    /// <exception cref="TlsAlertException"><c>record_overflow</c> for a fragment over 2^14 + 256 bytes.</exception>
    /// <exception cref="EndOfStreamException">The transport ended inside a record.</exception>
    internal async ValueTask<byte[]?> ReadRecordAsync(CancellationToken cancellationToken)
    {
        if (record is null)
        {
            if (!await FillAsync(header, atBoundary: true, cancellationToken).ConfigureAwait(false))
            {
                return null;
            }

            record = StartRecord();
        }

        await FillAsync(record, atBoundary: false, cancellationToken).ConfigureAwait(false);
        var whole = record;
        record = null;
        filled = 0;
        return whole;
    }

    private byte[] StartRecord()
    {
        var length = BinaryPrimitives.ReadUInt16BigEndian(header.AsSpan(3));
        if (length > MaximumFragmentLength)
        {
            throw new TlsAlertException(TlsAlert.RecordOverflow, "A record's fragment is at most 2^14 + 256 bytes.");
        }

        var started = new byte[HeaderLength + length];
        header.CopyTo(started, 0);
        return started;
    }

    // Fills the buffer from where the last call left off.
    private async ValueTask<bool> FillAsync(byte[] buffer, bool atBoundary, CancellationToken cancellationToken)
    {
        while (filled < buffer.Length)
        {
            var count = TakePending(buffer.AsMemory(filled));
            if (count == 0)
            {
                count = await transport.ReadAsync(buffer.AsMemory(filled), cancellationToken).ConfigureAwait(false);
            }

            if (count == 0)
            {
                return filled == 0 && atBoundary
                    ? false
                    : throw new EndOfStreamException("The connection ended inside a TLS record.");
            }

            filled += count;
        }

        return true;
    }
    private int TakePending(Memory<byte> buffer)
    {
        var count = Math.Min(buffer.Length, pending.Length);
        pending[..count].CopyTo(buffer);
        pending = pending[count..];
        return count;
    }
}
