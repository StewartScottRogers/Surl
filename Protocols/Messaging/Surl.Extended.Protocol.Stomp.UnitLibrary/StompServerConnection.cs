using System.Runtime.ExceptionServices;
using System.Security.Cryptography;
using System.Text;
using Surl.MessageBus;
using Surl.Protocol.Abstractions;

namespace Surl.Extended.Protocol.Stomp;

/// <summary>
/// One STOMP connection (ADR-0118): CONNECT or STOMP within the time
/// <see cref="ExchangeContext.GetFirstHeadTimeLeft"/> gives when the read starts, CONNECTED or
/// ERROR, then frames, under no head timeout, routed through the shared bus until DISCONNECT, the
/// client's close, a silent heart-beating client, a slow consumer or an ERROR. Once connected,
/// every byte the server sends goes through one <see cref="StompOutbox"/>, in order, but the slow
/// consumer's ERROR, written after the outbox stopped. Every ERROR the server closes for has
/// <see cref="StompServerOptions.ErrorWriteDeadline"/> to be written.
/// </summary>
internal sealed partial class StompServerConnection
{
    /// <summary>How long the server keeps reading, and discarding, after an ERROR (decision 6).</summary>
    public static readonly TimeSpan Linger = TimeSpan.FromSeconds(1);

    private const int SessionHexDigits = 32;

    private readonly IConnection connection;
    private readonly ExchangeContext context;
    private readonly IAuthenticationPolicy policy;
    private readonly Surl.MessageBus.MessageBus bus;
    private readonly StompServerOptions options;
    private readonly StompFrameReader reader;
    private readonly StompOutbox outbox;
    private readonly CancellationTokenSource stopReading = new();
    private readonly CancellationTokenSource stopBeating = new();
    private readonly CancellationTokenSource giveUpWriting = new();
    private CancellationTokenSource? violationDeadline;
    private CancellationTokenRegistration giveUpWritingAtDeadline;
    private StompVersion version;
    private StompHeartBeat clientHeartBeat;
    private string? account;
    private BusConnection? busConnection;
    private bool dropped;
    private readonly PublishingConnectionProgress progress;

    public StompServerConnection(
        IConnection connection, ExchangeContext context, IAuthenticationPolicy policy, Surl.MessageBus.MessageBus bus, StompServerOptions options)
    {
        this.connection = connection;
        this.context = context;
        this.policy = policy;
        this.bus = bus;
        this.options = options;
        progress = bus.PublishingConnections.Join();
        reader = new StompFrameReader(connection, context.Limits.MaxLineBytes, MaxBodyBytes(context.Limits, bus), progress) { Clock = context.TimeProvider };
        outbox = new StompOutbox(options.PendingBytesLimit);
    }

    private BusConnection OnBus => busConnection!;

    // ADR-0118 decision 8: the smaller of --max-message (0 is off) and the bus's own message bound.
    // A SEND becomes a bus message of its body alone, so the bus never finds one too large.
    private static long MaxBodyBytes(ExchangeLimits limits, Surl.MessageBus.MessageBus bus) =>
        limits.MaxMessageBytes > 0 ? Math.Min(limits.MaxMessageBytes, bus.MaxMessageBytes) : bus.MaxMessageBytes;

    public async Task ServeAsync()
    {
        try
        {
            if (await ConnectWithinHeadTimeoutAsync())
            {
                await ServeConnectedAsync();
            }
        }
        catch (StompProtocolViolationException violation)
        {
            // Only a violation before CONNECTED gets here: later ones are answered through the outbox.
            NoteViolation(violation);
            await CloseAfterErrorAsync(StartErrorWriteDeadline(), async cancellationToken =>
            {
                await connection.WriteAsync(StompFrameWriter.Encode(violation.Error, reader.Version), cancellationToken);
                return true;
            });
        }
        finally
        {
            progress.Dispose();
            outbox.Dispose();
            stopReading.Dispose();
            stopBeating.Dispose();
            // Waits for a deadline firing now, so it never cancels a disposed source.
            giveUpWritingAtDeadline.Dispose();
            violationDeadline?.Dispose();
            giveUpWriting.Dispose();
        }
    }

    // Decision 3 and ADR-0006 amendment 6: a complete CONNECT has what is left of the first head
    // clock; past it, close with no bytes.
    private async ValueTask<bool> ConnectWithinHeadTimeoutAsync()
    {
        using var headTimeout = new CancellationTokenSource(context.GetFirstHeadTimeLeft(), context.TimeProvider);
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(context.CancellationToken, headTimeout.Token);
        StompFrame? frame;
        try
        {
            frame = await reader.ReadFrameAsync(cancellation.Token);
        }
        catch (OperationCanceledException) when (!context.CancellationToken.IsCancellationRequested)
        {
            context.Log.Note("No CONNECT arrived within the head timeout; closed.");
            return false;
        }

        if (frame is null)
        {
            return false;
        }

        await ConnectAsync(frame);
        return true;
    }

    private async Task ConnectAsync(StompFrame frame)
    {
        if (frame.Command is not ("CONNECT" or "STOMP"))
        {
            throw new StompProtocolViolationException(
                StompErrors.NotConnected, $"{frame.Command} arrived before CONNECT", frame.Header("receipt"));
        }

        RequireNoBody(frame);
        var negotiated = NegotiateVersion(frame);
        var heartBeat = ReadHeartBeat(frame, negotiated);
        await LogInAsync(frame);
        version = negotiated;
        clientHeartBeat = heartBeat;
        reader.Version = negotiated;
        context.Log.Note($"CONNECT accepted: version {StompVersionNegotiation.Text(negotiated)}, host {frame.Header("host") ?? "(none)"}.");
        await WriteAsync(Connected(negotiated), null);
    }

    private static StompVersion NegotiateVersion(StompFrame frame)
    {
        var negotiated = StompVersionNegotiation.ChooseHighest(frame.Header("accept-version"));
        if (negotiated is null || (frame.Command == "STOMP" && negotiated == StompVersion.V1_0))
        {
            throw new StompProtocolViolationException(
                StompErrors.UnsupportedVersionFrame(), $"{frame.Command} named no version the server speaks");
        }

        return negotiated.Value;
    }

    // Decision 7: 1.0 has no heart-beating, so its heart-beat header is not read.
    private static StompHeartBeat ReadHeartBeat(StompFrame frame, StompVersion negotiated)
    {
        StompHeartBeat heartBeat = default;
        if (negotiated != StompVersion.V1_0 && !StompHeartBeat.TryParse(frame.Header("heart-beat"), out heartBeat))
        {
            throw new StompProtocolViolationException(StompErrors.InvalidHeartBeat, "CONNECT's heart-beat was not two intervals");
        }

        return heartBeat;
    }

    private async Task LogInAsync(StompFrame frame)
    {
        var userName = frame.Header("login");
        var password = userName is null ? null : (ReadOnlyMemory<byte>?)Encoding.UTF8.GetBytes(frame.Header("passcode") ?? string.Empty);
        var verdict = await policy.CheckPasswordLoginAsync(
            new PasswordLogin(context.Scheme, userName, password, connection.TlsSession, LoginExchange.Of(context)), context.CancellationToken);
        if (verdict is not (PasswordLoginVerdict.Accepted or PasswordLoginVerdict.AcceptedUnchecked))
        {
            throw new StompProtocolViolationException(
                StompErrors.AuthenticationFailed, $"CONNECT's login was refused ({verdict})");
        }

        // The logged-in account, or none, is the caller topic access judges (decision 3).
        account = userName;
    }

    private StompFrame Connected(StompVersion negotiated)
    {
        var headers = new List<KeyValuePair<string, string>> { new("version", StompVersionNegotiation.Text(negotiated)) };
        if (negotiated != StompVersion.V1_0)
        {
            headers.Add(new("heart-beat", options.HeartBeatOffer.ToString()));
        }

        // Informational only (no later frame presents it), so it comes from the seedable source (ADR-0124 decision 6).
        Span<byte> sessionBytes = stackalloc byte[SessionHexDigits / 2];
        context.Identifiers.NextBytes(sessionBytes);
        headers.Add(new("session", Convert.ToHexStringLower(sessionBytes)));
        headers.Add(new("server", "surl"));
        return new StompFrame("CONNECTED", headers, ReadOnlyMemory<byte>.Empty);
    }

    // Reading, writing and heart-beating run side by side; however the reading ends, the
    // subscriptions end (their unacknowledged queue messages go back), open transactions are
    // aborted, the outbox drains - after a violation only until its deadline - and an ERROR
    // written in time is followed by lingering.
    private async Task ServeConnectedAsync()
    {
        busConnection = bus.Connect(account, BusExchange.Of(context));
        var writing = WriteThenStopReadingAsync();
        var beating = HeartBeatAsync(stopBeating.Token);
        var failure = await ReadAnsweringViolationAsync();
        await StopAsync(beating, writing);
        failure?.Throw();
        await FinishAsync(writing);
    }

    // Reads frames until the reading ends; a violation starts its deadline, which stops the writer,
    // and is answered ERROR through the outbox. Any other failure is handed back rather than thrown,
    // so the connection stops before it leaves.
    private async Task<ExceptionDispatchInfo?> ReadAnsweringViolationAsync()
    {
        try
        {
            await ReadFramesAsync();
            return null;
        }
        catch (StompProtocolViolationException violation)
        {
            // A COMMIT refused partway has published what came before the refusal.
            await SaveBusAsync();
            NoteViolation(violation);
            violationDeadline = StartErrorWriteDeadline();
            giveUpWritingAtDeadline = violationDeadline.Token.Register(giveUpWriting.Cancel);
            outbox.Enqueue(StompFrameWriter.Encode(violation.Error, version));
            return null;
        }
        catch (Exception exception)
        {
            return ExceptionDispatchInfo.Capture(exception);
        }
    }

    private void NoteViolation(StompProtocolViolationException violation) =>
        context.Log.Note($"{violation.Message}; answered ERROR '{violation.Error.Header("message")}' and closed.");

    // However the reading ended - cancelled or failed too - the subscriptions end, the
    // heart-beats stop, and the writer drains and stops before anything leaves the connection.
    private async Task StopAsync(Task beating, Task writing)
    {
        EndSession();
        await stopBeating.CancelAsync();
        await beating;
        outbox.Complete();
        await Task.WhenAny(writing);

        // Last: what an auto subscription's writes did not reach goes back to its queue, and what
        // went back, marked redelivered, is written to the bus's files. A failed write is only
        // noted, so it never replaces the failure that ended the reading.
        OnBus.Dispose();
        await SaveBusAsync();
    }

    // A slow consumer's cut-off replaces a violation's ERROR, which its outbox dropped.
    private async Task FinishAsync(Task writing)
    {
        if (violationDeadline is not null && !outbox.HasOverflowed)
        {
            await CloseAfterErrorAsync(violationDeadline, async _ =>
            {
                await writing;
                return true;
            });
            return;
        }

        await writing;
        if (dropped)
        {
            connection.Abort();
        }
        else if (outbox.HasOverflowed)
        {
            await CutOffSlowConsumerAsync();
        }
        else
        {
            await connection.CompleteWritesAsync(context.CancellationToken);
        }
    }

    // However the writing ends - the outbox drained, a slow consumer, a failed write or a
    // violation's deadline - reading stops with it.
    private async Task WriteThenStopReadingAsync()
    {
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(context.CancellationToken, giveUpWriting.Token);
        try
        {
            await outbox.WriteAllAsync(connection, cancellation.Token);
        }
        finally
        {
            stopReading.Cancel();
        }
    }

    private async Task ReadFramesAsync()
    {
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(context.CancellationToken, stopReading.Token);
        try
        {
            while (!disconnected && await reader.ReadFrameAsync(cancellation.Token) is { } frame)
            {
                await AnswerOrApplyFaultAsync(frame);
            }
        }
        catch (OperationCanceledException) when (!context.CancellationToken.IsCancellationRequested)
        {
            // Stopped by the writer's end or the heart-beat watch: the connection closes with no more bytes.
        }
    }

    // BL-1062: a fault rule may hold the frame, drop the connection once what is queued is written, or answer ERROR.
    private async Task AnswerOrApplyFaultAsync(StompFrame frame)
    {
        var fault = await StompFrameFaults.FindAsync(context, account, frame);
        if (fault is null)
        {
            await AnswerAsync(frame);
        }
        else if (fault.Kind == FaultKind.Drop)
        {
            dropped = true;
            disconnected = true;
        }
        else
        {
            context.Log.Note($"{frame.Command} answered ERROR by fault rule {fault.Id}.");
            throw new StompProtocolViolationException(fault.Reply!, $"{frame.Command} met fault rule {fault.Id}", frame.Header("receipt"));
        }
    }

    // Decision 8: best effort, its deadline starting at the cut-off (ADR-0006 amendment 3);
    // whatever happens, the connection then closes.
    private Task CutOffSlowConsumerAsync()
    {
        context.Log.Note($"More than {options.PendingBytesLimit} bytes waited unwritten; answered ERROR '{StompErrors.ResourceLimitExceeded}' and closed.");
        return CloseAfterErrorAsync(StartErrorWriteDeadline(), WriteSlowConsumerErrorAsync);
    }

    private async Task<bool> WriteSlowConsumerErrorAsync(CancellationToken cancellationToken)
    {
        try
        {
            await connection.WriteAsync(StompFrameWriter.Encode(StompErrors.Frame(StompErrors.ResourceLimitExceeded), version), cancellationToken);
            return true;
        }
        catch (IOException exception)
        {
            context.Log.Note($"The slow consumer's ERROR was not written ({exception.GetType().Name}).");
            return false;
        }
    }

    private CancellationTokenSource StartErrorWriteDeadline() => new(StompServerOptions.ErrorWriteDeadline, context.TimeProvider);

    // ADR-0006 section 5 and amendment 3: writing the ERROR, the bytes queued ahead of it included,
    // and completing the writes end at the deadline; past it the connection is closed as it is,
    // never aborted. The linger follows only an ERROR written, and writes completed, in time.
    private async Task CloseAfterErrorAsync(CancellationTokenSource deadline, Func<CancellationToken, Task<bool>> writeErrorAsync)
    {
        bool written;
        using (deadline)
        using (var cancellation = CancellationTokenSource.CreateLinkedTokenSource(context.CancellationToken, deadline.Token))
        {
            try
            {
                written = await writeErrorAsync(cancellation.Token);

                // A TLS close_notify takes no token, so the wait for the half-close is cut off itself.
                await connection.CompleteWritesAsync(cancellation.Token).AsTask().WaitAsync(cancellation.Token);
            }
            catch (OperationCanceledException) when (!context.CancellationToken.IsCancellationRequested)
            {
                context.Log.Note("The ERROR and the end of writes missed the one-second write deadline; closed without lingering.");
                return;
            }
        }

        if (written)
        {
            await LingerAsync();
        }
    }

    // The grammar gives only SEND a body.
    private static void RequireNoBody(StompFrame frame)
    {
        if (!frame.Body.IsEmpty)
        {
            throw new StompProtocolViolationException(
                StompErrors.MalformedFrame, $"{frame.Command} carried a body", frame.Header("receipt"));
        }
    }

    // Decision 6 ("Connection Lingering"): read and discard what the client still sends, up to a
    // second, so the ERROR is read before the close rather than lost to a reset.
    private async Task LingerAsync()
    {
        using var linger = new CancellationTokenSource(Linger, context.TimeProvider);
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(context.CancellationToken, linger.Token);
        var discard = new byte[4096];
        try
        {
            while (await connection.ReadAsync(discard, cancellation.Token) > 0)
            {
            }
        }
        catch (OperationCanceledException) when (!context.CancellationToken.IsCancellationRequested)
        {
        }
    }

    private ValueTask WriteAsync(StompFrame frame, StompVersion? escaping) =>
        connection.WriteAsync(StompFrameWriter.Encode(frame, escaping), context.CancellationToken);

    private void Enqueue(StompFrame frame) => outbox.Enqueue(StompFrameWriter.Encode(frame, version));
}
