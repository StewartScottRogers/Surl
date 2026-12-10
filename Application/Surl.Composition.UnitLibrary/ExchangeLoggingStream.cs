using Surl.Protocol.Abstractions;

namespace Surl.Composition;

/// <summary>
/// A pair of streams seen as one: reads come from <paramref name="input"/> and writes go to <paramref name="output"/>,
/// and each byte moved is handed to <paramref name="log"/> as received or sent. It is how an <c>mcp+stdio:</c> session's
/// standard input and output reach the same exchange log the serving engine gives a connection, and so the event stream.
/// </summary>
/// <remarks>Only the asynchronous reads, writes and flush are supported; the rest throw <see cref="NotSupportedException"/>.</remarks>
/// <param name="input">The stream the client writes to.</param>
/// <param name="output">The stream the client reads from.</param>
/// <param name="log">The exchange's log.</param>
internal sealed class ExchangeLoggingStream(Stream input, Stream output, IExchangeLog log) : Stream
{
    /// <inheritdoc/>
    public override bool CanRead => true;

    /// <inheritdoc/>
    public override bool CanSeek => false;

    /// <inheritdoc/>
    public override bool CanWrite => true;

    /// <inheritdoc/>
    public override long Length => throw new NotSupportedException();

    /// <inheritdoc/>
    public override long Position
    {
        get => throw new NotSupportedException();
        set => throw new NotSupportedException();
    }

    /// <inheritdoc/>
    public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
    {
        var count = await input.ReadAsync(buffer, cancellationToken);
        log.BytesReceived(buffer.Span[..count]);
        return count;
    }

    /// <inheritdoc/>
    public override async ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
    {
        await output.WriteAsync(buffer, cancellationToken);
        log.BytesSent(buffer.Span);
    }

    /// <inheritdoc/>
    public override Task FlushAsync(CancellationToken cancellationToken) => output.FlushAsync(cancellationToken);

    /// <inheritdoc/>
    public override void Flush() => throw new NotSupportedException();

    /// <inheritdoc/>
    public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

    /// <inheritdoc/>
    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

    /// <inheritdoc/>
    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

    /// <inheritdoc/>
    public override void SetLength(long value) => throw new NotSupportedException();
}
