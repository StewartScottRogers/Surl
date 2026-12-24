namespace Surl.HttpServing;

/// <summary>
/// A write-only <see cref="Stream"/> that hands every byte to an <see cref="HttpAnswerChunkWriter"/> - a connection's
/// write, or one that counts for a cut - so the content store can copy a file straight into it.
/// </summary>
/// <remarks>
/// Only asynchronous writes are supported: a synchronous write would block on the network,
/// and reading, seeking and lengths mean nothing here.
/// </remarks>
internal sealed class ChunkWriterStream : Stream
{
    private readonly HttpAnswerChunkWriter write;

    /// <summary>
    /// Creates a stream that writes through <paramref name="write"/>.
    /// </summary>
    /// <param name="write">What every write goes to.</param>
    public ChunkWriterStream(HttpAnswerChunkWriter write)
    {
        ArgumentNullException.ThrowIfNull(write);

        this.write = write;
    }

    /// <inheritdoc/>
    public override bool CanRead => false;

    /// <inheritdoc/>
    public override bool CanSeek => false;

    /// <inheritdoc/>
    public override bool CanWrite => true;

    /// <inheritdoc/>
    public override long Length => throw new NotSupportedException("A connection has no length.");

    /// <inheritdoc/>
    public override long Position
    {
        get => throw new NotSupportedException("A connection has no position.");
        set => throw new NotSupportedException("A connection has no position.");
    }

    /// <summary>
    /// Whether the writer has thrown, so a caller copying a file into this
    /// stream can tell a failure of the write from a failure of the file.
    /// </summary>
    public bool HasFailedWrite { get; private set; }

    /// <inheritdoc/>
    public override async ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
    {
        try
        {
            await write(buffer, cancellationToken);
        }
        catch
        {
            HasFailedWrite = true;
            throw;
        }
    }

    /// <inheritdoc/>
    public override Task WriteAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
        WriteAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

    /// <summary>
    /// Does nothing: every write has already been handed to the writer.
    /// </summary>
    public override void Flush()
    {
    }

    /// <inheritdoc/>
    public override Task FlushAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    /// <summary>
    /// Not supported: only asynchronous writes reach the writer.
    /// </summary>
    /// <param name="buffer">Unused.</param>
    /// <param name="offset">Unused.</param>
    /// <param name="count">Unused.</param>
    /// <exception cref="NotSupportedException">Always.</exception>
    public override void Write(byte[] buffer, int offset, int count) =>
        throw new NotSupportedException("Write to a connection asynchronously.");

    /// <summary>
    /// Not supported: the stream is write-only.
    /// </summary>
    /// <param name="buffer">Unused.</param>
    /// <param name="offset">Unused.</param>
    /// <param name="count">Unused.</param>
    /// <returns>Never returns.</returns>
    /// <exception cref="NotSupportedException">Always.</exception>
    public override int Read(byte[] buffer, int offset, int count) =>
        throw new NotSupportedException("The stream is write-only.");

    /// <summary>
    /// Not supported: a connection cannot seek.
    /// </summary>
    /// <param name="offset">Unused.</param>
    /// <param name="origin">Unused.</param>
    /// <returns>Never returns.</returns>
    /// <exception cref="NotSupportedException">Always.</exception>
    public override long Seek(long offset, SeekOrigin origin) =>
        throw new NotSupportedException("A connection cannot seek.");

    /// <summary>
    /// Not supported: a connection has no length.
    /// </summary>
    /// <param name="value">Unused.</param>
    /// <exception cref="NotSupportedException">Always.</exception>
    public override void SetLength(long value) =>
        throw new NotSupportedException("A connection has no length.");
}
