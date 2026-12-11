using System.Buffers;

namespace Surl.Protocol.Abstractions;

/// <summary>
/// An <see cref="IStreamReceivedBytesRedactor"/> that also rewrites the bytes the server sent on each stream of a
/// multiplexed transport, so the exchange log never holds a body the server withholds (ADR-0182, amendment 38). The
/// engine calls these members from one place at a time, on the instance it keeps for the exchange's streams.
/// </summary>
public interface IStreamSentBytesRedactor : IStreamReceivedBytesRedactor
{
    /// <summary>
    /// Takes the next bytes the server sent on one stream, in stream order and in whatever chunking they were
    /// written, and writes at once what may be logged: nothing is held back for a later call.
    /// </summary>
    /// <param name="streamId">The stream the bytes were sent on.</param>
    /// <param name="sent">The bytes sent.</param>
    /// <param name="output">Where the loggable bytes are appended.</param>
    void RedactSentStream(long streamId, ReadOnlySpan<byte> sent, ArrayBufferWriter<byte> output);

    /// <summary>
    /// Takes a piece of a frame's payload the server sent, as it reported it through
    /// <see cref="IDecryptedBytesSink.SentFramePayload"/>, and writes at once what may be logged.
    /// </summary>
    /// <param name="streamId">The stream the payload was sent on.</param>
    /// <param name="payload">The piece of the payload.</param>
    /// <param name="output">Where the loggable bytes are appended.</param>
    void RedactSentFramePayload(long streamId, ReadOnlySpan<byte> payload, ArrayBufferWriter<byte> output);
}
