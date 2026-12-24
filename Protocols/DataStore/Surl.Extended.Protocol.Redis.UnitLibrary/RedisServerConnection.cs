using Surl.MessageBus;
using Surl.Protocol.Abstractions;

namespace Surl.Extended.Protocol.Redis;

/// <summary>
/// Answers one connection to the <see cref="RedisServer"/>, command after command, until it
/// ends. <see cref="RedisServer"/> documents the answers. The first command has the time
/// <see cref="ExchangeContext.GetFirstHeadTimeLeft"/> gives when <see cref="ServeAsync"/> starts;
/// each later one has the whole <see cref="ExchangeLimits.HeadTimeout"/> from its first byte.
/// </summary>
internal sealed class RedisServerConnection : IDisposable
{
    private readonly IConnection connection;
    private readonly ExchangeContext context;
    private readonly IAuthenticationPolicy authenticationPolicy;
    private readonly RedisKeyspace keyspace;
    private readonly RedisPubSub pubSub;
    private readonly long clientId;

    // Joined for the connection's life: caught up while it waits for its client (ADR-0100 decision 3.11).
    private readonly PublishingConnectionProgress progress;
    private readonly RedisCommandReader reader;
    private readonly RedisLogins logins;
    private readonly RedisReplyWriter writer;

    /// <summary>Joins the bus's publishing connections for the connection.</summary>
    /// <param name="connection">The accepted connection.</param>
    /// <param name="context">The exchange's context: its limits, log, clock and cancellation token.</param>
    /// <param name="authenticationPolicy">Judges logins, and is asked once whether an anonymous caller is let in.</param>
    /// <param name="clientId">The connection's client id.</param>
    /// <param name="keyspace">The server's 16 databases, shared by every connection.</param>
    /// <param name="pubSub">The server's channels and patterns, shared by every connection.</param>
    public RedisServerConnection(
        IConnection connection,
        ExchangeContext context,
        IAuthenticationPolicy authenticationPolicy,
        long clientId,
        RedisKeyspace keyspace,
        RedisPubSub pubSub)
    {
        this.connection = connection;
        this.context = context;
        this.authenticationPolicy = authenticationPolicy;
        this.clientId = clientId;
        this.keyspace = keyspace;
        this.pubSub = pubSub;
        progress = pubSub.JoinPublishingConnections();
        reader = new RedisCommandReader(connection, context.Limits, progress);
        logins = new RedisLogins(authenticationPolicy, context, connection.TlsSession);
        writer = new RedisReplyWriter(connection, pubSub.MaxUnsentMessageBytes, context.CancellationToken);
    }

    /// <summary>Leaves the bus's publishing connections.</summary>
    public void Dispose() => progress.Dispose();

    /// <summary>Answers the connection until it ends, then leaves every channel and pattern it subscribed to.</summary>
    /// <returns>A task that completes when the exchange is over.</returns>
    public async Task ServeAsync()
    {
        using var firstCommandTimeout = StartHeadTimeout(context.GetFirstHeadTimeLeft());
        var anonymous = await authenticationPolicy.CheckPasswordLoginAsync(
            new PasswordLogin(context.Scheme, null, null, connection.TlsSession, LoginExchange.Of(context)), context.CancellationToken);
        var subscriber = new RedisSubscriber(new RedisSession(clientId, anonymous == PasswordLoginVerdict.AcceptedUnchecked), writer) { Exchange = BusExchange.Of(context) };
        try
        {
            await ServeCommandsAsync(subscriber, firstCommandTimeout);
        }
        catch (OperationCanceledException) when (writer.IsClosedByWriter && !context.CancellationToken.IsCancellationRequested)
        {
            context.Log.Note("A subscriber's messages could not be sent in time; closed with no more bytes.");
        }
        finally
        {
            pubSub.UnsubscribeAll(subscriber);
        }
    }

    private async Task ServeCommandsAsync(RedisSubscriber subscriber, CancellationTokenSource? firstCommandTimeout)
    {
        var outcome = await ReadWithinHeadTimeoutAsync(subscriber.Session, firstCommandTimeout);
        while (outcome is not null && await AnswerAsync(subscriber, outcome))
        {
            outcome = await ReadNextCommandAsync(subscriber.Session);
        }
    }

    // A head clock that cancels after timeLeft, or null when the head timeout is infinite.
    private CancellationTokenSource? StartHeadTimeout(TimeSpan timeLeft) =>
        timeLeft == Timeout.InfiniteTimeSpan
            ? null
            : new CancellationTokenSource(timeLeft, context.TimeProvider);

    // A later command has the whole head timeout from its first byte (ADR-0106 decision 6); the
    // wait for that byte is the engine's idle timeout's.
    private async ValueTask<RedisCommandReadOutcome?> ReadNextCommandAsync(RedisSession session)
    {
        if (!await reader.WaitForCommandStartAsync(writer.Token))
        {
            return RedisCommandReadOutcome.ConnectionClosed;
        }

        using var commandTimeout = StartHeadTimeout(context.Limits.HeadTimeout);
        return await ReadWithinHeadTimeoutAsync(session, commandTimeout);
    }

    // The command, or null when the head timeout ended the read.
    private async ValueTask<RedisCommandReadOutcome?> ReadWithinHeadTimeoutAsync(RedisSession session, CancellationTokenSource? headTimeout)
    {
        reader.AppliesUnauthenticatedLimits = !session.MayRunEveryCommand;
        if (headTimeout is null)
        {
            return await reader.ReadCommandAsync(writer.Token);
        }

        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(writer.Token, headTimeout.Token);
        try
        {
            return await reader.ReadCommandAsync(cancellation.Token);
        }
        catch (OperationCanceledException) when (!writer.Token.IsCancellationRequested)
        {
            context.Log.Note("No complete command within the head timeout; closed with no reply.");
            return null;
        }
    }

    // Whether the connection stays open for another command.
    private async ValueTask<bool> AnswerAsync(RedisSubscriber subscriber, RedisCommandReadOutcome outcome)
    {
        switch (outcome.Kind)
        {
            case RedisCommandReadOutcomeKind.Command:
                return await AnswerCommandAsync(subscriber, outcome.Arguments);
            case RedisCommandReadOutcomeKind.ProtocolError:
                await AnswerProtocolErrorAsync(outcome.ErrorReply!);
                return false;
            case RedisCommandReadOutcomeKind.CommandTooLarge:
                context.Log.Note("A command passed --max-filesize plus 64 KiB; closed with no reply.");
                return false;
            default:
                return false;
        }
    }

    // A protocol error gets RedisServer.ProtocolErrorWriteDeadline to be written and the connection
    // half-closed; a peer that does not read it in time is closed all the same, never aborted
    // (ADR-0006, section 5). The deadline is linked to shutdown, never to the exchange's token, so
    // an error being written when the exchange is cancelled for a limit still gets its time (ADR-0059).
    private async ValueTask AnswerProtocolErrorAsync(RespValue error)
    {
        using var deadline = new CancellationTokenSource(RedisServer.ProtocolErrorWriteDeadline, context.TimeProvider);
        using var deadlineOrShutdown = CancellationTokenSource.CreateLinkedTokenSource(deadline.Token, context.ShutdownToken);
        try
        {
            await writer.WriteLastReplyAsync(error.Encode(), deadlineOrShutdown.Token);
            context.Log.Note("A command could not be framed; answered the protocol error and closed.");
        }
        catch (OperationCanceledException) when (!context.ShutdownToken.IsCancellationRequested && !writer.IsClosedByWriter)
        {
            context.Log.Note("A command could not be framed, and the protocol error was not written within the one-second write deadline; closed.");
        }
    }

    private async ValueTask<bool> AnswerCommandAsync(RedisSubscriber subscriber, IReadOnlyList<byte[]> arguments)
    {
        if (await ReplyToAsync(subscriber, arguments) is not { } reply)
        {
            return false;
        }

        await writer.WriteAsync(reply.Encode());
        if (!subscriber.Session.IsQuitting)
        {
            return true;
        }

        await writer.CompleteWritesAsync();
        return false;
    }

    // As Redis: an unknown command and a wrong argument count are answered before the login
    // check, which comes before the subscribed-context check, which comes before the fault plan
    // (ADR-0124), which comes before the command runs. Null when a fault rule dropped the connection.
    private async ValueTask<RespValue?> ReplyToAsync(RedisSubscriber subscriber, IReadOnlyList<byte[]> arguments)
    {
        if (!RedisCommandTable.TryFind(arguments, out var command, out var refusal))
        {
            return refusal;
        }

        var session = subscriber.Session;
        if (!command.IsServedBeforeLogin && !session.MayRunEveryCommand)
        {
            return RedisErrorReplies.AuthenticationRequired;
        }

        if (RedisPubSubCommands.RefusalWhileSubscribed(command, subscriber) is { } subscribedRefusal)
        {
            return subscribedRefusal;
        }

        var fault = await RedisCommandFaults.FindAndApplyAsync(context, connection, command, arguments, session);
        if (fault.IsDropped)
        {
            return null;
        }

        if (fault.Error is { } chosenError)
        {
            return chosenError;
        }

        var now = context.TimeProvider.GetUtcNow().ToUnixTimeMilliseconds();
        return await command.Answer(new RedisCommandCall(arguments, session, logins, keyspace, pubSub, subscriber, context, now));
    }
}
