using Surl.Protocol.Abstractions;

namespace Surl.Protocol.Ftp;

/// <summary>
/// The upload of one <c>STOR</c> or <c>APPE</c>, read from its data connection: the data
/// connection is opened, and the <c>150</c> reply sent, at the first read, so a content store
/// that refuses the upload as not permitted before reading it refuses it before any data
/// connection is used (ADR-0052, decision 8). One it refuses as too large before reading it
/// still opens its data connection, to close it
/// (<see cref="OpenIfUnopenedThenCloseConnectionAsync"/>).
/// </summary>
/// <remarks>
/// Under <c>PROT P</c> the data connection's TLS handshake runs after the <c>150</c>. A read
/// after the data connection could not be opened, or its handshake failed or was not complete
/// within the head timeout, throws <see cref="FtpDataConnectionNotOpenedException"/>. A read
/// the data connection fails with <see cref="IOException"/> sets
/// <see cref="ConnectionReadFailed"/>, so the caller can tell the client going away from the
/// file system failing. Disposing it disposes the data
/// connection, if one was opened - one whose handshake did not finish, the exchange cancelled
/// during it included, too - which closes it without a reset. One whose handshake fails is reset
/// by <see cref="FtpDataConnections.ProtectAsync"/>; otherwise it is reset only by
/// <see cref="AbortConnection"/>, for an upload that broke or that the file system failed;
/// one refused as too large is closed (<see cref="OpenIfUnopenedThenCloseConnectionAsync"/>).
/// </remarks>
internal sealed class DataConnectionUploadStream : Stream
{
    private readonly FtpDataConnections dataConnections;
    private readonly Func<ValueTask> sendOpeningReplyAsync;
    private IConnection? connection;

    /// <summary>
    /// Creates the stream; the constructor opens nothing.
    /// </summary>
    /// <param name="dataConnections">The data connection the session prepared.</param>
    /// <param name="sendOpeningReplyAsync">Sends the <c>150</c> reply once the data connection is open.</param>
    public DataConnectionUploadStream(FtpDataConnections dataConnections, Func<ValueTask> sendOpeningReplyAsync)
    {
        this.dataConnections = dataConnections;
        this.sendOpeningReplyAsync = sendOpeningReplyAsync;
    }

    /// <summary>
    /// Whether a read from the data connection failed with <see cref="IOException"/>.
    /// </summary>
    public bool ConnectionReadFailed { get; private set; }

    public override bool CanRead => true;

    public override bool CanSeek => false;

    public override bool CanWrite => false;

    public override long Length => throw new NotSupportedException("A connection has no length.");

    public override long Position
    {
        get => throw new NotSupportedException("A connection has no position.");
        set => throw new NotSupportedException("A connection has no position.");
    }

    /// <summary>
    /// Resets the data connection, if one is open, so the client never takes a broken upload,
    /// or one the file system failed, for a finished one.
    /// </summary>
    public void AbortConnection() => connection?.Abort();

    /// <summary>
    /// Closes the data connection of an upload refused as too large: disposes it, which
    /// completes its writes, and never resets it (ADR-0052, Amendment 1). One not yet opened -
    /// the content store refused the upload before its first read - is opened first, <c>150</c>
    /// and TLS handshake included.
    /// </summary>
    /// <exception cref="FtpDataConnectionNotOpenedException">
    /// The data connection was not yet open and could not be opened.
    /// </exception>
    public async ValueTask OpenIfUnopenedThenCloseConnectionAsync()
    {
        var closing = connection ?? await OpenAsync();
        connection = null;
        await closing.DisposeAsync();
    }

    public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
    {
        connection ??= await OpenAsync();
        try
        {
            return await connection.ReadAsync(buffer, cancellationToken);
        }
        catch (IOException)
        {
            ConnectionReadFailed = true;
            throw;
        }
    }

    public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
        ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

    public override async ValueTask DisposeAsync()
    {
        if (connection is not null)
        {
            await connection.DisposeAsync();
        }

        await base.DisposeAsync();
    }

    public override void Flush()
    {
    }

    public override int Read(byte[] buffer, int offset, int count) =>
        throw new NotSupportedException("Read from a connection asynchronously.");

    public override long Seek(long offset, SeekOrigin origin) =>
        throw new NotSupportedException("A connection cannot seek.");

    public override void SetLength(long value) =>
        throw new NotSupportedException("A connection has no length.");

    public override void Write(byte[] buffer, int offset, int count) =>
        throw new NotSupportedException("The stream is read-only.");

    private async ValueTask<IConnection> OpenAsync()
    {
        var opened = await dataConnections.OpenAsync() ?? throw new FtpDataConnectionNotOpenedException();

        // Held from here, so disposing the stream closes it whatever cuts the opening off, the
        // exchange's cancellation during the handshake included.
        connection = opened;
        await sendOpeningReplyAsync();

        return await dataConnections.ProtectAsync(opened) ? opened : throw new FtpDataConnectionNotOpenedException();
    }
}
