using Surl.Protocol.Abstractions;

namespace Surl.LineProtocol;

/// <summary>
/// Reads CRLF-ended command lines, counted runs, dot-stuffed bodies and SASL continuations from
/// one connection through one buffer (ADR-0050, decision 8), for the SMTP, IMAP and POP3 servers.
/// </summary>
/// <remarks>
/// <para>
/// A line ends only at CRLF; a bare LF or a bare CR is part of the line (RFC 5321, section
/// 2.3.8). A line is at most <see cref="ExchangeLimits.MaxLineBytes"/> bytes, its CRLF included
/// (ADR-0006, section 1), and the buffer is never filled past that limit while a line is read,
/// so no byte past it is read. Bytes after a line stay buffered for the next read, so pipelined
/// commands are answered in order.
/// </para>
/// <para>
/// A head clock bounds how long one line may take to arrive. The first line gets the time the
/// reader is created with, counted from its creation: the head timeout
/// (<see cref="ExchangeLimits.HeadTimeout"/>) unless another time is given. A server that means
/// to follow ADR-0006 Amendment 6 passes <see cref="ExchangeContext.GetFirstHeadTimeLeft"/>,
/// read as it creates the reader. Every later line gets the whole head timeout from its first
/// byte: when a read returns it or, for a byte already buffered, when the line is asked for. The
/// clock stops when the line is complete. A time above 4294967294 milliseconds (about 49.7 days),
/// more than a timer can wait, means no timeout.
/// </para>
/// <para>
/// A server whose command goes on past a line reads the rest of it under that line's clock
/// (ADR-0055, Amendment 3), with <see cref="ReadCountedRunUnderLineClockAsync"/> and
/// <see cref="ReadLineUnderLineClockAsync"/>. The line clock is that of the line last returned by
/// <see cref="ReadLineAsync"/>, called directly or by <see cref="ReadSaslContinuationAsync"/>. It
/// ends when that line's time has passed since that line's clock started, so the time spent
/// between such reads counts against it. It cuts off a wait for more bytes and does not refuse
/// bytes already buffered. A <see cref="ReadCountedRunAsync"/> run and a
/// <see cref="ReadDotStuffedBodyAsync"/> body are under no head clock; the engine's idle timeout
/// and maximum duration cancel them through the caller's token.
/// </para>
/// <para>
/// Outcomes are values, not exceptions: the server answers each in its own words (ADR-0006,
/// section 5). It is not safe for concurrent calls, and after any outcome but a successful one
/// the caller stops reading.
/// </para>
/// </remarks>
public sealed class CrlfLineReader : IDisposable
{
    private const int InitialBufferBytes = 1024;

    private static readonly TimeSpan MaxTimerDelay = TimeSpan.FromMilliseconds(uint.MaxValue - 1.0);

    private readonly IConnection connection;
    private readonly long maxLineBytes;
    private readonly long maxUploadBytes;
    private readonly TimeSpan headTimeout;
    private readonly TimeProvider timeProvider;
    private byte[] buffer = new byte[InitialBufferBytes];
    private int bufferedStart;
    private int bufferedEnd;
    private int scannedCount;
    private TimeSpan currentLineTimeout;
    private long currentLineClockStart;
    private CancellationTokenSource? headTimeoutClock;

    // When the clock of the line last returned by ReadLineAsync started, and the time it allowed;
    // null until a line has been returned. The start means nothing for an infinite time.
    private (long Start, TimeSpan Timeout)? lastLineClock;

    /// <summary>
    /// Creates a reader over <paramref name="connection"/> and starts the first line's clock with
    /// the whole head timeout.
    /// </summary>
    /// <param name="connection">The connection to read from.</param>
    /// <param name="limits">The exchange's limits: the line limit, the head timeout (above 4294967294 milliseconds it means no timeout) and the upload limit; a size of 0 means no limit.</param>
    /// <param name="timeProvider">The clock the head timeout runs on.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    public CrlfLineReader(IConnection connection, ExchangeLimits limits, TimeProvider timeProvider)
        : this(connection, limits, timeProvider, HeadTimeoutOf(limits))
    {
    }

    /// <summary>
    /// Creates a reader over <paramref name="connection"/> and starts the first line's clock with
    /// <paramref name="firstLineTimeout"/>; every later line gets the whole head timeout.
    /// </summary>
    /// <param name="connection">The connection to read from.</param>
    /// <param name="limits">The exchange's limits: the line limit, the head timeout and the upload limit; a size of 0 means no limit.</param>
    /// <param name="timeProvider">The clock the line timeouts run on.</param>
    /// <param name="firstLineTimeout">
    /// How long, from now, the first line has to arrive; it may be shorter or longer than the head
    /// timeout. <see cref="TimeSpan.Zero"/> means the first line times out at once, and
    /// <see cref="Timeout.InfiniteTimeSpan"/> that it never does; a time above 4294967294
    /// milliseconds, more than a timer can wait, also means no timeout.
    /// </param>
    /// <exception cref="ArgumentNullException">A reference argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="firstLineTimeout"/> is negative and not
    /// <see cref="Timeout.InfiniteTimeSpan"/>.
    /// </exception>
    public CrlfLineReader(IConnection connection, ExchangeLimits limits, TimeProvider timeProvider, TimeSpan firstLineTimeout)
    {
        ArgumentNullException.ThrowIfNull(connection);
        ArgumentNullException.ThrowIfNull(limits);
        ArgumentNullException.ThrowIfNull(timeProvider);
        if (firstLineTimeout < TimeSpan.Zero && firstLineTimeout != Timeout.InfiniteTimeSpan)
        {
            throw new ArgumentOutOfRangeException(
                nameof(firstLineTimeout),
                firstLineTimeout,
                "The first line's timeout must be zero or more, or Timeout.InfiniteTimeSpan.");
        }

        this.connection = connection;
        maxLineBytes = limits.MaxLineBytes;
        maxUploadBytes = limits.MaxUploadBytes;
        headTimeout = TimerDelay(limits.HeadTimeout);
        this.timeProvider = timeProvider;
        currentLineTimeout = TimerDelay(firstLineTimeout);
        StartHeadTimeout();
    }

    private int BufferedCount => bufferedEnd - bufferedStart;

    /// <summary>
    /// Reads the next CRLF-ended line.
    /// </summary>
    /// <param name="cancellationToken">The exchange's cancellation; cuts the read off.</param>
    /// <returns>The line without its CRLF, or the named reason there is none.</returns>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> cut the read off.</exception>
    /// <exception cref="IOException">The connection was aborted, reset or failed.</exception>
    public async ValueTask<CrlfLineReadResult> ReadLineAsync(CancellationToken cancellationToken)
    {
        if (BufferedCount > 0)
        {
            StartHeadTimeout();
        }

        while (true)
        {
            if (TakeBufferedLine() is { } result)
            {
                if (result.Outcome == CrlfLineReadOutcome.LineRead)
                {
                    EndLineClock();
                }

                return result;
            }

            if (await FillLineAsync(headTimeoutClock, cancellationToken) is { } outcome)
            {
                return CrlfLineReadResult.NoLine(outcome);
            }

            StartHeadTimeout();
        }
    }

    /// <summary>
    /// Reads a further CRLF-ended line of a command, under the clock of the line last returned by
    /// <see cref="ReadLineAsync"/> and with no clock of its own. The line clock stays that line's.
    /// </summary>
    /// <param name="cancellationToken">The exchange's cancellation; cuts the read off.</param>
    /// <returns>
    /// The line without its CRLF, or the named reason there is none;
    /// <see cref="CrlfLineReadOutcome.HeadTimedOut"/> when the line clock ran out while more bytes
    /// were awaited.
    /// </returns>
    /// <exception cref="InvalidOperationException"><see cref="ReadLineAsync"/> has returned no line yet.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> cut the read off.</exception>
    /// <exception cref="IOException">The connection was aborted, reset or failed.</exception>
    public async ValueTask<CrlfLineReadResult> ReadLineUnderLineClockAsync(CancellationToken cancellationToken)
    {
        using var clock = ResumeLastLineClock();

        while (true)
        {
            if (TakeBufferedLine() is { } result)
            {
                return result;
            }

            if (await FillLineAsync(clock, cancellationToken) is { } outcome)
            {
                return CrlfLineReadResult.NoLine(outcome);
            }
        }
    }

    /// <summary>
    /// Reads one SASL continuation line with <see cref="ReadLineAsync"/>'s bounds and outcomes,
    /// and classifies it with <see cref="SaslContinuationLine.Classify"/>.
    /// </summary>
    /// <param name="cancellationToken">The exchange's cancellation; cuts the read off.</param>
    /// <returns>The decoded response, or the named reason there is none.</returns>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> cut the read off.</exception>
    /// <exception cref="IOException">The connection was aborted, reset or failed.</exception>
    public async ValueTask<SaslContinuationReadResult> ReadSaslContinuationAsync(CancellationToken cancellationToken)
    {
        var line = await ReadLineAsync(cancellationToken);

        return line.Outcome switch
        {
            CrlfLineReadOutcome.LineRead => SaslContinuationLine.Classify(line.Line),
            CrlfLineReadOutcome.Closed => SaslContinuationReadResult.NoResponse(SaslContinuationOutcome.Closed),
            CrlfLineReadOutcome.LineTooLong => SaslContinuationReadResult.NoResponse(SaslContinuationOutcome.LineTooLong),
            _ => SaslContinuationReadResult.NoResponse(SaslContinuationOutcome.HeadTimedOut),
        };
    }

    /// <summary>
    /// Copies the next <paramref name="byteCount"/> bytes, buffered first, to
    /// <paramref name="destination"/> under no head clock: an IMAP literal (<c>{n}</c>), bounded
    /// by the caller.
    /// </summary>
    /// <param name="byteCount">How many bytes to copy.</param>
    /// <param name="destination">Where the bytes go.</param>
    /// <param name="cancellationToken">The exchange's cancellation; cuts the read off.</param>
    /// <returns><see langword="true"/> when every byte was copied; <see langword="false"/> when the peer closed first.</returns>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> cut the read off.</exception>
    /// <exception cref="IOException">The connection was aborted, reset or failed.</exception>
    public async ValueTask<bool> ReadCountedRunAsync(long byteCount, Stream destination, CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(byteCount);
        ArgumentNullException.ThrowIfNull(destination);

        var remaining = byteCount;
        while (remaining > 0)
        {
            if (BufferedCount == 0 && await ReadMoreAsync(int.MaxValue, clock: null, cancellationToken) == 0)
            {
                return false;
            }

            remaining -= await CopyBufferedAsync(remaining, destination, cancellationToken);
        }

        return true;
    }

    /// <summary>
    /// Copies the next <paramref name="byteCount"/> bytes, buffered first, to
    /// <paramref name="destination"/>, under the clock of the line last returned by
    /// <see cref="ReadLineAsync"/>: an IMAP literal (<c>{n}</c>) inside a command, bounded by the
    /// caller. The line clock stays that line's.
    /// </summary>
    /// <param name="byteCount">How many bytes to copy.</param>
    /// <param name="destination">Where the bytes go.</param>
    /// <param name="cancellationToken">The exchange's cancellation; cuts the read off.</param>
    /// <returns>
    /// <see cref="CountedRunReadOutcome.RunRead"/> when every byte was copied, or the reason the
    /// rest did not arrive.
    /// </returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="byteCount"/> is negative.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="destination"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException"><see cref="ReadLineAsync"/> has returned no line yet.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> cut the read off.</exception>
    /// <exception cref="IOException">The connection was aborted, reset or failed.</exception>
    public async ValueTask<CountedRunReadOutcome> ReadCountedRunUnderLineClockAsync(
        long byteCount,
        Stream destination,
        CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(byteCount);
        ArgumentNullException.ThrowIfNull(destination);
        using var clock = ResumeLastLineClock();

        var remaining = byteCount;
        while (remaining > 0)
        {
            if (BufferedCount == 0 && await FillCountedRunAsync(clock, cancellationToken) is { } outcome)
            {
                return outcome;
            }

            remaining -= await CopyBufferedAsync(remaining, destination, cancellationToken);
        }

        return CountedRunReadOutcome.RunRead;
    }

    /// <summary>
    /// Reads a dot-stuffed body up to CRLF <c>.</c> CRLF (RFC 5321, section 4.5.2), unstuffed,
    /// into <paramref name="destination"/>, bounded by <see cref="ExchangeLimits.MaxUploadBytes"/>.
    /// </summary>
    /// <remarks>
    /// The body's first line counts as following a CRLF. The body's final CRLF is written; the
    /// terminator's <c>.</c> CRLF is not. A bare LF or a bare CR never ends the body. Bytes after
    /// the terminator stay buffered for the next line. Past the upload limit nothing more is read.
    /// </remarks>
    /// <param name="destination">Where the unstuffed body goes.</param>
    /// <param name="cancellationToken">The exchange's cancellation; cuts the read off.</param>
    /// <returns>How the read ended and how many bytes were written.</returns>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> cut the read off.</exception>
    /// <exception cref="IOException">The connection was aborted, reset or failed.</exception>
    public async ValueTask<DotStuffedBodyReadResult> ReadDotStuffedBodyAsync(Stream destination, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(destination);

        var unstuffer = new DotUnstuffer();
        long written = 0;
        while (true)
        {
            if (BufferedCount == 0 && await ReadMoreAsync(int.MaxValue, clock: null, cancellationToken) == 0)
            {
                return new DotStuffedBodyReadResult(DotStuffedBodyReadOutcome.Closed, written);
            }

            var unstuffed = new byte[BufferedCount + 1];
            var step = unstuffer.Unstuff(buffer.AsSpan(bufferedStart, BufferedCount), unstuffed);
            Consume(step.Consumed);
            if (maxUploadBytes > 0 && written + step.Written > maxUploadBytes)
            {
                return new DotStuffedBodyReadResult(DotStuffedBodyReadOutcome.BodyTooLarge, written);
            }

            await destination.WriteAsync(unstuffed.AsMemory(0, step.Written), cancellationToken);
            written += step.Written;
            if (step.Ended)
            {
                return new DotStuffedBodyReadResult(DotStuffedBodyReadOutcome.BodyRead, written);
            }
        }
    }

    /// <summary>
    /// Throws away every buffered byte. A server calls it after reading a <c>STARTTLS</c> or
    /// <c>STLS</c> line and before <see cref="IConnection.UpgradeToTlsAsync"/>, so pipelined
    /// plaintext is never run as a command (ADR-0010, section 1).
    /// </summary>
    /// <returns>How many bytes were thrown away, for the server's log note.</returns>
    public int DiscardBuffered()
    {
        var discarded = BufferedCount;
        bufferedStart = 0;
        bufferedEnd = 0;
        scannedCount = 0;

        return discarded;
    }

    /// <summary>
    /// Stops the head clock, if one is running.
    /// </summary>
    public void Dispose() => StopHeadTimeout();

    // The length of the buffered line with its CRLF, or 0 when no CRLF is buffered yet. The scan
    // resumes one byte back, so a CR that ended the last scan is paired with an LF read since.
    private int FindLineLength()
    {
        var from = Math.Max(0, scannedCount - 1);
        var found = buffer.AsSpan(bufferedStart + from, BufferedCount - from).IndexOf("\r\n"u8);
        scannedCount = BufferedCount;

        return found < 0 ? 0 : from + found + 2;
    }

    // The buffered line, or LineTooLong for a buffered line past the limit or once the limit is
    // buffered without a CRLF; null when more bytes are needed.
    private CrlfLineReadResult? TakeBufferedLine()
    {
        var lineLength = FindLineLength();
        if (lineLength > 0)
        {
            // A counted run or a body read can buffer a whole line past the limit.
            return maxLineBytes > 0 && lineLength > maxLineBytes
                ? CrlfLineReadResult.NoLine(CrlfLineReadOutcome.LineTooLong)
                : CrlfLineReadResult.Read(TakeLine(lineLength));
        }

        return maxLineBytes > 0 && BufferedCount >= maxLineBytes
            ? CrlfLineReadResult.NoLine(CrlfLineReadOutcome.LineTooLong)
            : null;
    }

    private byte[] TakeLine(int lineLength)
    {
        var line = buffer.AsSpan(bufferedStart, lineLength - 2).ToArray();
        Consume(lineLength);

        return line;
    }

    private void Consume(int byteCount)
    {
        bufferedStart += byteCount;
        scannedCount = 0;
    }

    // Copies up to maxBytes of what is buffered to destination; returns how many it copied.
    private async ValueTask<int> CopyBufferedAsync(long maxBytes, Stream destination, CancellationToken cancellationToken)
    {
        var taken = (int)Math.Min(maxBytes, BufferedCount);
        await destination.WriteAsync(buffer.AsMemory(bufferedStart, taken), cancellationToken);
        Consume(taken);

        return taken;
    }

    // Reads more of a line; returns why no more will come, or null when some arrived.
    private async ValueTask<CrlfLineReadOutcome?> FillLineAsync(CancellationTokenSource? clock, CancellationToken cancellationToken)
    {
        var room = maxLineBytes > 0 ? maxLineBytes - BufferedCount : int.MaxValue;

        return await ReadMoreUnlessTimedOutAsync((int)Math.Min(room, int.MaxValue), clock, cancellationToken) switch
        {
            null => CrlfLineReadOutcome.HeadTimedOut,
            0 => CrlfLineReadOutcome.Closed,
            _ => null,
        };
    }

    // Reads more of a counted run; returns why no more will come, or null when some arrived.
    private async ValueTask<CountedRunReadOutcome?> FillCountedRunAsync(CancellationTokenSource? clock, CancellationToken cancellationToken) =>
        await ReadMoreUnlessTimedOutAsync(int.MaxValue, clock, cancellationToken) switch
        {
            null => CountedRunReadOutcome.HeadTimedOut,
            0 => CountedRunReadOutcome.Closed,
            _ => null,
        };

    // ReadMoreAsync, with null for a read that something other than the caller's token cancelled.
    private async ValueTask<int?> ReadMoreUnlessTimedOutAsync(int maxBytes, CancellationTokenSource? clock, CancellationToken cancellationToken)
    {
        try
        {
            return await ReadMoreAsync(maxBytes, clock, cancellationToken);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return null;
        }
    }

    // Reads at most maxBytes more into the buffer, under clock when there is one.
    private async ValueTask<int> ReadMoreAsync(int maxBytes, CancellationTokenSource? clock, CancellationToken cancellationToken)
    {
        MakeRoomToRead();
        var destination = buffer.AsMemory(bufferedEnd, Math.Min(maxBytes, buffer.Length - bufferedEnd));
        var read = await ReadWithinAsync(destination, clock, cancellationToken);
        bufferedEnd += read;

        return read;
    }

    private async ValueTask<int> ReadWithinAsync(Memory<byte> destination, CancellationTokenSource? clock, CancellationToken cancellationToken)
    {
        if (clock is null)
        {
            return await connection.ReadAsync(destination, cancellationToken);
        }

        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, clock.Token);

        return await connection.ReadAsync(destination, cancellation.Token);
    }

    private void MakeRoomToRead()
    {
        buffer.AsSpan(bufferedStart, BufferedCount).CopyTo(buffer);
        bufferedEnd = BufferedCount;
        bufferedStart = 0;

        if (bufferedEnd == buffer.Length)
        {
            Array.Resize(ref buffer, buffer.Length * 2);
        }
    }

    private void StartHeadTimeout()
    {
        if (headTimeoutClock is null && currentLineTimeout != Timeout.InfiniteTimeSpan)
        {
            currentLineClockStart = timeProvider.GetTimestamp();
            headTimeoutClock = new CancellationTokenSource(currentLineTimeout, timeProvider);
        }
    }

    // The line is complete: keeps its clock's start and time for the reads under it, stops the
    // clock, and gives the next line the whole head timeout.
    private void EndLineClock()
    {
        lastLineClock = (currentLineClockStart, currentLineTimeout);
        StopHeadTimeout();
        currentLineTimeout = headTimeout;
    }

    // A clock that ends when the last line's clock would have, already ended when that instant has
    // passed; null when that line's time was infinite.
    private CancellationTokenSource? ResumeLastLineClock()
    {
        var (start, timeout) = lastLineClock
            ?? throw new InvalidOperationException("No line has been read yet, so there is no line clock to read under.");
        if (timeout == Timeout.InfiniteTimeSpan)
        {
            return null;
        }

        var timeLeft = timeout - timeProvider.GetElapsedTime(start);

        return new CancellationTokenSource(timeLeft > TimeSpan.Zero ? timeLeft : TimeSpan.Zero, timeProvider);
    }

    // A time a timer cannot wait is no timeout at all.
    private static TimeSpan TimerDelay(TimeSpan time) =>
        time > MaxTimerDelay ? Timeout.InfiniteTimeSpan : time;

    private static TimeSpan HeadTimeoutOf(ExchangeLimits limits)
    {
        ArgumentNullException.ThrowIfNull(limits);

        return limits.HeadTimeout;
    }

    private void StopHeadTimeout()
    {
        headTimeoutClock?.Dispose();
        headTimeoutClock = null;
    }
}
