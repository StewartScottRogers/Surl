using System.Buffers;

namespace Surl.Protocol.Abstractions;

/// <summary>
/// An <see cref="IReceivedBytesRedactor"/> that also rewrites the bytes the server sent, so the exchange log never
/// holds a body the server withholds, such as an access token in a response (ADR-0182, amendment 38). The engine
/// calls <see cref="IReceivedBytesRedactor.ObserveSent"/> with the same bytes first, then logs what this writes.
/// </summary>
public interface ISentBytesRedactor : IReceivedBytesRedactor
{
    /// <summary>
    /// Takes the next bytes the server sent on the connection, in order and in whatever chunking they were
    /// written, and writes at once what may be logged: nothing is held back for a later call.
    /// </summary>
    /// <param name="sent">The bytes sent.</param>
    /// <param name="output">Where the loggable bytes are appended.</param>
    void RedactSent(ReadOnlySpan<byte> sent, ArrayBufferWriter<byte> output);
}
