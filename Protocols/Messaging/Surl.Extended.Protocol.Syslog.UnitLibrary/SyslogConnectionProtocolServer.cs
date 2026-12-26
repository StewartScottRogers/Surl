using Surl.Protocol.Abstractions;

namespace Surl.Extended.Protocol.Syslog;

/// <summary>
/// Receives syslog over TCP (RFC 6587) and TLS (RFC 5425): the stream is split into messages by
/// <see cref="SyslogFrameReader"/> and each is published to the message bus. Nothing is ever
/// written to the sender. A frame Surl itself cuts off, by closing, is not published
/// (ADR-0232 decision 5).
/// </summary>
public sealed class SyslogConnectionProtocolServer : IConnectionProtocolServer
{
    private readonly SyslogPublisher publisher;

    /// <summary>Creates a server publishing to <paramref name="bus"/>.</summary>
    /// <param name="bus">The message bus every broker shares.</param>
    public SyslogConnectionProtocolServer(MessageBus.MessageBus bus) => publisher = new SyslogPublisher(bus);

    /// <inheritdoc/>
    public IReadOnlyList<string> Schemes { get; } = Array.AsReadOnly(["syslog", "syslogs"]);

    /// <summary>Publishes the connection's messages until either side ends it.</summary>
    /// <param name="connection">The sender's connection.</param>
    /// <param name="context">The exchange.</param>
    /// <returns>A task that ends when no more is to be read.</returns>
    /// <exception cref="OperationCanceledException">The exchange was cancelled.</exception>
    public async Task ServeAsync(IConnection connection, ExchangeContext context)
    {
        ArgumentNullException.ThrowIfNull(connection);
        ArgumentNullException.ThrowIfNull(context);

        NoteSenderCertificate(connection, context.Log);
        var reader = new SyslogFrameReader(connection, context.Limits.MaxMessageBytes);
        try
        {
            await ReceiveFramesAsync(reader, connection, context);
        }
        catch (OperationCanceledException) when (context.CancellationToken.IsCancellationRequested)
        {
            NoteUnfinishedFrame(reader, context.Log);
            throw;
        }
    }

    private static void NoteSenderCertificate(IConnection connection, IExchangeLog log)
    {
        if (connection.TlsSession?.ClientCertificate is { } certificate)
        {
            log.Note($"syslogs sender certificate: subject={certificate.Subject}");
        }
    }

    private static void NoteUnfinishedFrame(SyslogFrameReader reader, IExchangeLog log)
    {
        if (reader.UnfinishedByteCount > 0)
        {
            log.Note($"syslog frame unfinished when Surl closed the connection: {reader.UnfinishedByteCount} bytes not published");
        }
    }

    private async Task ReceiveFramesAsync(SyslogFrameReader reader, IConnection connection, ExchangeContext context)
    {
        var (timedOut, frame) = await ReadFirstFrameAsync(reader, context);
        if (timedOut)
        {
            context.Log.Note("The first syslog frame was not complete within the head timeout; closed.");
            NoteUnfinishedFrame(reader, context.Log);
            return;
        }

        while (frame is not null && await ServeFrameAsync(frame, connection, context))
        {
            frame = await reader.ReadAsync(context.CancellationToken);
        }

        // A read Surl's own close broke can end as the sender's would, with an IOException.
        if (context.CancellationToken.IsCancellationRequested)
        {
            NoteUnfinishedFrame(reader, context.Log);
        }
    }

    // The first frame has what is left of the first head clock; later ones are bounded only by the
    // idle timeout and the maximum duration (ADR-0006, section 1 and Amendment 6).
    private static async ValueTask<(bool TimedOut, SyslogFrame? Frame)> ReadFirstFrameAsync(
        SyslogFrameReader reader, ExchangeContext context)
    {
        var timeLeft = context.GetFirstHeadTimeLeft();
        if (timeLeft == Timeout.InfiniteTimeSpan)
        {
            return (false, await reader.ReadAsync(context.CancellationToken));
        }

        using var headTimeout = new CancellationTokenSource(timeLeft, context.TimeProvider);
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(context.CancellationToken, headTimeout.Token);
        try
        {
            var frame = await reader.ReadAsync(cancellation.Token);
            return headTimeout.IsCancellationRequested && frame is null or { IsCutOff: true }
                ? (true, null)
                : (false, frame);
        }
        catch (OperationCanceledException) when (!context.CancellationToken.IsCancellationRequested)
        {
            return (true, null);
        }
    }

    // False when the connection is to be read no further.
    private async ValueTask<bool> ServeFrameAsync(SyslogFrame frame, IConnection connection, ExchangeContext context)
    {
        if (frame.Kind == SyslogFrameKind.TooLong)
        {
            context.Log.Note("A syslog frame was longer than --max-message allows; closed, nothing published.");
            return false;
        }

        if (frame.IsCutOff && context.CancellationToken.IsCancellationRequested)
        {
            return false;
        }

        var message = frame.MalformedReason is { } reason
            ? SyslogMessage.Malformed(frame.Bytes, reason)
            : SyslogMessageReader.Read(frame.Bytes);
        return await publisher.PublishAsync(message, context, connection);
    }
}
