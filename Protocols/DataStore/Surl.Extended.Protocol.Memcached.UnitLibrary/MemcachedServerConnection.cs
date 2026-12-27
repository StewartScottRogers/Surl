using System.Text;
using Surl.Protocol.Abstractions;

namespace Surl.Extended.Protocol.Memcached;

/// <summary>
/// Reads one connection to the <see cref="MemcachedServer"/>, command after command, until it ends:
/// the head timeout, the login a connection must make, and each command's data block.
/// </summary>
internal sealed class MemcachedServerConnection
{
    /// <summary>The longest data block a login may declare before the connection is closed.</summary>
    private const int MaxLoginByteCount = 16384;

    private readonly IConnection connection;
    private readonly ExchangeContext context;
    private readonly MemcachedLogins logins;
    private readonly MemcachedCommandAnswers answers;
    private readonly MemcachedStatistics statistics;
    private readonly MemcachedItems items;
    private readonly MemcachedCommandReader reader;
    private bool awaitsLogin;
    private string? account;

    /// <summary>Prepares to read <paramref name="connection"/>.</summary>
    public MemcachedServerConnection(
        IConnection connection,
        ExchangeContext context,
        MemcachedLogins logins,
        MemcachedCommandAnswers answers,
        MemcachedStatistics statistics,
        MemcachedItems items,
        bool needsLogin)
    {
        this.connection = connection;
        this.context = context;
        this.logins = logins;
        this.answers = answers;
        this.statistics = statistics;
        this.items = items;
        awaitsLogin = needsLogin;
        reader = new MemcachedCommandReader(connection, context.Limits) { AllowsLongRetrievalLines = !needsLogin };
    }

    /// <summary>Answers the connection until it ends.</summary>
    public async Task ServeAsync()
    {
        var open = await ServeNextCommandAsync(context.GetFirstHeadTimeLeft());

        // A later command's head timeout starts at its first byte; waiting for that byte is the idle timeout's.
        while (open && await reader.WaitForCommandStartAsync(context.CancellationToken))
        {
            open = await ServeNextCommandAsync(context.Limits.HeadTimeout);
        }
    }

    // Whether the connection stays open. The head timeout bounds the reads of the line and its data block only.
    private async ValueTask<bool> ServeNextCommandAsync(TimeSpan headTimeLeft)
    {
        using var headTimeout = new CancellationTokenSource(headTimeLeft, context.TimeProvider);
        using var reads = CancellationTokenSource.CreateLinkedTokenSource(context.CancellationToken, headTimeout.Token);

        try
        {
            return await ServeLineAsync(reads.Token);
        }
        catch (OperationCanceledException) when (!context.CancellationToken.IsCancellationRequested)
        {
            context.Log.Note("No complete command within the head timeout; closed with no reply.");
            return false;
        }
    }

    private async ValueTask<bool> ServeLineAsync(CancellationToken reads)
    {
        var read = await reader.ReadLineAsync(reads);

        if (read.Kind != MemcachedLineReadKind.Line)
        {
            NoteLineTooLong(read.Kind);
            return false;
        }

        return awaitsLogin
            ? await ServeLineBeforeLoginAsync(read.Line, reads)
            : await ServeCommandLineAsync(read.Line, reads);
    }

    private void NoteLineTooLong(MemcachedLineReadKind kind)
    {
        if (kind == MemcachedLineReadKind.LineTooLong)
        {
            context.Log.Note("A line passed its bound (--max-line); closed with no reply.");
        }
    }

    // Before a login, a set is the login and every other line is refused; its data is read as lines.
    private async ValueTask<bool> ServeLineBeforeLoginAsync(ReadOnlyMemory<byte> line, CancellationToken reads)
    {
        if (!TryReadLoginLine(line.Span, out var byteCount))
        {
            await answers.WriteLineAsync(MemcachedReplyLines.Unauthenticated);
            return true;
        }

        if (byteCount > MaxLoginByteCount)
        {
            await CloseWithLimitRefusalAsync(MemcachedReplyLines.BadAuthenticationTokenFormat);
            return false;
        }

        var block = await reader.ReadDataBlockAsync((int)byteCount, reads);

        if (block.Kind == MemcachedDataBlockReadKind.ConnectionClosed)
        {
            return false;
        }

        await answers.WriteLineAsync(await LoginReplyAsync(block));
        return true;
    }

    // A refusal for a limit gets MemcachedServer.LimitRefusalWriteDeadline to be written and the connection
    // half-closed; a peer that does not read it in time is closed all the same, never aborted (ADR-0006 section 5).
    private async ValueTask CloseWithLimitRefusalAsync(string line)
    {
        using var deadline = new CancellationTokenSource(MemcachedServer.LimitRefusalWriteDeadline, context.TimeProvider);
        using var deadlineOrShutdown = CancellationTokenSource.CreateLinkedTokenSource(deadline.Token, context.ShutdownToken);

        try
        {
            await connection.WriteAsync(Encoding.ASCII.GetBytes(line + "\r\n"), deadlineOrShutdown.Token);
            await connection.CompleteWritesAsync(deadlineOrShutdown.Token);
        }
        catch (OperationCanceledException) when (!context.ShutdownToken.IsCancellationRequested)
        {
            context.Log.Note("A login's data block passed 16384 bytes, and the refusal was not written within the one-second write deadline; closed.");
        }
    }

    private static bool TryReadLoginLine(ReadOnlySpan<byte> line, out ulong byteCount)
    {
        var words = MemcachedCommandLine.SplitAtSpaces(line);
        byteCount = 0;

        return words.Count >= 5
            && words[0].AsSpan().SequenceEqual("set"u8)
            && MemcachedNumbers.TryReadUnsigned(words[4], uint.MaxValue, out byteCount);
    }

    private async ValueTask<string> LoginReplyAsync(MemcachedDataBlockReadOutcome block)
    {
        if (block.Kind == MemcachedDataBlockReadKind.Unterminated)
        {
            return MemcachedReplyLines.BadCommandLineTermination;
        }

        if (MemcachedCredentials.Read(block.Value.Span) is not { } credentials)
        {
            return MemcachedReplyLines.BadAuthenticationTokenFormat;
        }

        if (!await logins.TryLogInAsync(credentials))
        {
            return MemcachedReplyLines.AuthenticationFailure;
        }

        account = credentials.UserName;
        awaitsLogin = false;
        reader.AllowsLongRetrievalLines = true;
        return MemcachedReplyLines.Stored;
    }

    private async ValueTask<bool> ServeCommandLineAsync(ReadOnlyMemory<byte> line, CancellationToken reads)
    {
        var outcome = MemcachedCommandLine.Read(line.Span);

        if (outcome.Command is { } command)
        {
            return command.TakesDataBlock
                ? await ServeStorageCommandAsync(command, reads)
                : await RunAsync(command, default);
        }

        if (outcome.ClosesConnection)
        {
            context.Log.Note("An HTTP request line arrived; closed with no reply.");
            return false;
        }

        if (!outcome.NoReply)
        {
            await answers.WriteLineAsync(outcome.RefusalLine!);
        }

        return true;
    }

    private async ValueTask<bool> ServeStorageCommandAsync(MemcachedCommand command, CancellationToken reads)
    {
        if (command.ByteCount > items.MaxValueByteCount)
        {
            return await RefuseTooLargeValueAsync(command, reads);
        }

        var block = await reader.ReadDataBlockAsync(command.ByteCount, reads);

        if (block.Kind == MemcachedDataBlockReadKind.ConnectionClosed)
        {
            return false;
        }

        if (await OptionalLoginReplyAsync(command, block) is { } loginReply)
        {
            await answers.ReplyAsync(command, loginReply);
            return true;
        }

        statistics.CountStorageCommand();

        if (block.Kind == MemcachedDataBlockReadKind.Unterminated)
        {
            await answers.ReplyAsync(command, MemcachedReplyLines.BadDataChunk);
            return true;
        }

        return await RunAsync(command, block.Value);
    }

    private async ValueTask<bool> RefuseTooLargeValueAsync(MemcachedCommand command, CancellationToken reads)
    {
        await answers.ReplyAsync(command, MemcachedReplyLines.ObjectTooLarge);

        if (command.Verb == MemcachedVerb.Set)
        {
            items.Delete(command.Keys[0], context.ExchangeId);
        }

        return await reader.DiscardDataBlockAsync(command.ByteCount, reads);
    }

    // The reply when the set is a right login under the key auth, which is stored nowhere; otherwise null.
    private async ValueTask<string?> OptionalLoginReplyAsync(MemcachedCommand command, MemcachedDataBlockReadOutcome block) =>
        block.Kind == MemcachedDataBlockReadKind.Data
        && command.Verb == MemcachedVerb.Set
        && command.Keys[0].AsSpan().SequenceEqual("auth"u8)
            ? await logins.ReplyToOptionalLoginAsync(block.Value)
            : null;

    private async ValueTask<bool> RunAsync(MemcachedCommand command, ReadOnlyMemory<byte> value)
    {
        var fault = await MemcachedCommandFaults.FindAndApplyAsync(context, connection, command, account);

        if (fault.IsDropped)
        {
            return false;
        }

        if (fault.ReplyLine is { } chosenReply)
        {
            await answers.ReplyAsync(command, chosenReply);
            return true;
        }

        if (await MemcachedCommandFaults.RunsOutOfSpaceAsync(context, command, account))
        {
            await answers.ReplyAsync(command, MemcachedReplyLines.OutOfMemoryStoring);
            return true;
        }

        return await answers.AnswerAsync(command, value);
    }
}
