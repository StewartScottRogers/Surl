using Surl.Content;

namespace Surl.Protocol.Ssh;

// Sink mode with -r (ADR-0199): D, C and E lines write a tree. A refused file or directory is
// answered with its error line and the upload goes on, as the client then sends nothing of it; a
// protocol error or a store failure ends the command.
internal sealed partial class ScpUploadHandler
{
    /// <summary>The most directories a recursive upload may have entered at once.</summary>
    public const int MaxDirectoryDepth = 64;

    private async Task<uint> ReceiveTreeAsync(ISshChannelDataStream channel, ScpChannelReader reader, CancellationToken cancellationToken)
    {
        var tree = new ScpTree(new ScpTarget(command.Path, path, null, PathIsDirectory: false));
        while (true)
        {
            var (line, tooLong) = await reader.ReadLineAsync(context.Limits.MaxLineBytes, cancellationToken);
            if (tooLong)
            {
                return await RefuseAsync(channel, path, "protocol error: line too long", null, cancellationToken);
            }

            if (line is null)
            {
                return EndTree(tree);
            }

            if (!await ReceiveLineAsync(channel, reader, tree, line, cancellationToken))
            {
                return 1;
            }
        }
    }

    // One control line; false once the command has to end.
    private async Task<bool> ReceiveLineAsync(ISshChannelDataStream channel, ScpChannelReader reader, ScpTree tree, byte[] line, CancellationToken cancellationToken)
    {
        if (ScpControlLine.TryReadTimes(line, out var time))
        {
            tree.PendingTime = time;
            await channel.WriteAsync(ScpReply.Ok, cancellationToken);

            return true;
        }

        var lastWriteTime = tree.PendingTime;
        tree.PendingTime = null;
        if (line is [(byte)'E'])
        {
            return await LeaveDirectoryAsync(channel, tree, cancellationToken);
        }

        var isDirectory = line is [(byte)'D', ..];
        var error = ReadEntry(line, out var header);
        if (header is null)
        {
            return await EndOnProtocolErrorAsync(channel, error, cancellationToken);
        }

        var target = ResolveTarget(tree.Current, header.Name);

        return await EndOnStoreFailureAsync(
            channel,
            target,
            () => isDirectory
                ? EnterDirectoryAsync(channel, tree, target, lastWriteTime, cancellationToken)
                : ReceiveTreeFileAsync(channel, reader, tree, header, lastWriteTime, target, cancellationToken),
            cancellationToken);
    }

    // A C or D line's header, or what is wrong with a line that is neither.
    private static string ReadEntry(byte[] line, out ScpFileHeader? header)
    {
        header = null;

        return line switch
        {
            [(byte)'D', ..] => ScpControlLine.ReadDirectory(line, out header),
            [(byte)'E', ..] => "unexpected line",
            _ => ScpControlLine.ReadFile(line, out header),
        };
    }

    private async Task<bool> EndOnProtocolErrorAsync(ISshChannelDataStream channel, string error, CancellationToken cancellationToken)
    {
        await RefuseAsync(channel, path, $"protocol error: {error}", null, cancellationToken);

        return false;
    }

    private async Task<bool> EndOnStoreFailureAsync(ISshChannelDataStream channel, ScpTarget target, Func<Task<bool>> receive, CancellationToken cancellationToken)
    {
        try
        {
            return await receive();
        }
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException)
        {
            await RefuseAfterFailureAsync(channel, target.Rendered, $"{target.Rendered}: write error", failure, cancellationToken);

            return false;
        }
    }

    // Refuses one file or directory; the upload goes on.
    private async Task<bool> RefuseEntryAsync(ISshChannelDataStream channel, ScpTree tree, ScpTarget target, (string Line, string? Reason) refusal, CancellationToken cancellationToken)
    {
        tree.Refused++;
        await RefuseAsync(channel, target.Rendered, refusal.Line, refusal.Reason, cancellationToken);

        return true;
    }

    private async Task<bool> EnterDirectoryAsync(ISshChannelDataStream channel, ScpTree tree, ScpTarget target, DateTimeOffset? lastWriteTime, CancellationToken cancellationToken)
    {
        var refusal = RefusalBeforeOpening(target) ?? MakeDirectory(tree.Entered.Count, target);
        if (refusal is not null)
        {
            return await RefuseEntryAsync(channel, tree, target, refusal.Value, cancellationToken);
        }

        // From here on the directory is the base of every entry, so it is entered as one.
        tree.Entered.Push((target with { PathIsDirectory = true }, lastWriteTime));
        tree.Directories++;
        await channel.WriteAsync(ScpReply.Ok, cancellationToken);

        return true;
    }

    // Makes the directory when it is missing; the refusal when it cannot be entered.
    private (string Line, string? Reason)? MakeDirectory(int depth, ScpTarget target)
    {
        var kind = store.GetEntryKind(target.Mapping!);
        if (kind == ContentEntryKind.File)
        {
            return ($"{target.Rendered}: Not a directory", null);
        }

        if (depth >= MaxDirectoryDepth)
        {
            return ($"{target.Rendered}: Too many levels of directories", null);
        }

        return kind == ContentEntryKind.Directory ? null : RefusalOfCreation(target, store.CreateDirectory(target.Mapping!));
    }

    private static (string Line, string? Reason)? RefusalOfCreation(ScpTarget target, ContentChangeResult result) => result switch
    {
        ContentChangeResult.Done => null,
        ContentChangeResult.NoSuchDirectory => ($"{target.Rendered}: No such file or directory", null),
        _ => ($"{target.Rendered}: Permission denied", null),
    };

    private async Task<bool> LeaveDirectoryAsync(ISshChannelDataStream channel, ScpTree tree, CancellationToken cancellationToken)
    {
        if (!tree.Entered.TryPop(out var left))
        {
            return await EndOnProtocolErrorAsync(channel, "unexpected E", cancellationToken);
        }

        return await EndOnStoreFailureAsync(
            channel,
            left.Directory,
            async () =>
            {
                // Set on leaving: writing the contents moves the directory's time.
                if (command.PreservesTimes && left.LastWriteTime is { } time)
                {
                    store.SetLastWriteTime(left.Directory.Mapping!, time);
                }

                await channel.WriteAsync(ScpReply.Ok, cancellationToken);

                return true;
            },
            cancellationToken);
    }

    private async Task<bool> ReceiveTreeFileAsync(
        ISshChannelDataStream channel,
        ScpChannelReader reader,
        ScpTree tree,
        ScpFileHeader header,
        DateTimeOffset? lastWriteTime,
        ScpTarget target,
        CancellationToken cancellationToken)
    {
        var refusal = RefusalBeforeOpening(target);
        ContentUploadSession? opened = null;
        if (refusal is null)
        {
            (opened, refusal) = await OpenCheckedAsync(target, header.Size, cancellationToken);
        }

        await using var session = opened;
        if (session is null)
        {
            return await RefuseEntryAsync(channel, tree, target, refusal!.Value, cancellationToken);
        }

        await channel.WriteAsync(ScpReply.Ok, cancellationToken);

        return await ReceiveBytesAsync(reader, session, header.Size, target, cancellationToken)
            && await CommitTreeFileAsync(channel, reader, tree, session, header, lastWriteTime, target, cancellationToken);
    }

    // The client sends \0 after a file's data and reads one reply: \0, or why it was not written.
    private async Task<bool> CommitTreeFileAsync(
        ISshChannelDataStream channel,
        ScpChannelReader reader,
        ScpTree tree,
        ContentUploadSession session,
        ScpFileHeader header,
        DateTimeOffset? lastWriteTime,
        ScpTarget target,
        CancellationToken cancellationToken)
    {
        var written = await session.CommitAsync(cancellationToken) == ContentUploadResult.Written;
        if (written)
        {
            FinishCommittedFile(header, lastWriteTime, target);
            tree.Files++;
        }

        var next = await reader.ReadByteAsync(cancellationToken);
        if (next > 0)
        {
            context.Log.Note($"SCP upload {target.Rendered} ended: the client sent byte 0x{next:X2} after the data");

            return false;
        }

        if (!written)
        {
            return await RefuseEntryAsync(channel, tree, target, ($"{target.Rendered}: write error", "the target can no longer take a file"), cancellationToken);
        }

        await channel.WriteAsync(ScpReply.Ok, cancellationToken);

        return true;
    }

    private uint EndTree(ScpTree tree)
    {
        var open = tree.Entered.Count;
        var notLeft = open == 0 ? string.Empty : $", {open} directories not left";
        context.Log.Note($"SCP upload {path}: recursive upload ended: {tree.Files} files received, {tree.Directories} directories entered, {tree.Refused} refused{notLeft}");

        return open == 0 && tree.Refused == 0 ? 0u : 1u;
    }

    // Where a recursive upload is: the directories entered, a T line's time waiting for its entry,
    // and what has been done.
    private sealed class ScpTree(ScpTarget root)
    {
        public Stack<(ScpTarget Directory, DateTimeOffset? LastWriteTime)> Entered { get; } = new();

        public ScpTarget Current => Entered.TryPeek(out var top) ? top.Directory : root;

        public DateTimeOffset? PendingTime { get; set; }

        public int Files { get; set; }

        public int Directories { get; set; }

        public int Refused { get; set; }
    }
}
