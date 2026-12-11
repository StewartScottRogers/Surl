using System.Text;
using Surl.Content;
using Surl.Protocol.Abstractions;

namespace Surl.Protocol.Ssh;

/// <summary>
/// SCP's sink mode, <c>scp -t</c>: surl receives one file into the content store, as curl's SCP
/// upload sends it (ADR-0054, decisions 1, 4, 12 and 13), or with <c>-r</c> a tree of files and
/// directories (ADR-0199).
/// </summary>
/// <remarks>
/// <para>
/// surl sends <c>\0</c> at once, then reads control lines of at most <c>--max-line</c> bytes: a
/// <c>T</c> line is kept for the file and answered <c>\0</c>; a <c>C</c> line names the file. The
/// target is <c>&lt;path&gt;/&lt;name&gt;</c> when the path names an existing directory, else the
/// path itself.
/// </para>
/// <para>
/// Every check is made on the <c>C</c> line, before any data is read, each refusal one
/// <c>\x01scp: ...</c> line and exit status 1: a malformed line (<c>protocol error: ...</c>),
/// uploads off (<c>Permission denied</c>), a refused path or a missing directory (<c>No such file
/// or directory</c>), <c>-d</c> and a path that is not a directory (<c>Not a directory</c>), a
/// hidden, <c>/.surl</c> or read-only target (<c>Permission denied</c>, ADR-0198), a directory
/// target (<c>Is a directory</c>), and a size past <c>--max-filesize</c> (<c>File too large</c>).
/// Otherwise surl sends <c>\0</c> and streams exactly the size's bytes into a
/// <see cref="ContentUploadSession"/>, committed once the last arrives: libssh2 sends no
/// <c>\0</c> after the data. A commit the store refuses, as for a file made read-only while its
/// data arrived, is <c>write error</c> and leaves the target unchanged. A <c>\0</c> or
/// <c>EOF</c> after the data is answered <c>\0</c>, exit status 0.
/// </para>
/// <para>
/// Data that ends early is discarded with the temporary file (ADR-0006 section 5), the target
/// untouched. A store failure is <c>write error</c>, its message in the verbose note only
/// (ADR-0006 section 3). The <c>C</c> line's mode is never kept.
/// </para>
/// <para>
/// Before the first <c>\0</c>, the fault plan is asked about the command; a chosen-error rule is
/// answered with byte 1, the rule's line and LF, exit status 1 (ADR-0135, <see cref="SshCommandFaults"/>).
/// </para>
/// </remarks>
/// <param name="store">The content store the file is written to.</param>
/// <param name="caller">Who logged in, on <c>scp</c>: the share access the target is checked against (ADR-0102 decision 2.2).</param>
/// <param name="command">The accepted <c>scp -t</c> command.</param>
/// <param name="context">The exchange: its log and <c>--max-line</c>.</param>
internal sealed partial class ScpUploadHandler(ContentStore store, ContentCaller caller, SshScpCommand command, ExchangeContext context) : ISshChannelHandler
{
    /// <summary>The most bytes read from the channel for one write to the store.</summary>
    public const int ChunkBytes = 32768;

    private static readonly ContentUploadOpening ReplacingOrCreating = new(StartsFromExistingBytes: false, CreatesMissingFile: true, RefusesExistingFile: false);

    private readonly string path = SshLogText.Render(Encoding.UTF8.GetBytes(command.Path));

    /// <inheritdoc/>
    public async Task<uint> RunAsync(ISshChannelDataStream channel, CancellationToken cancellationToken)
    {
        if (await SshCommandFaults.FindScpFaultAsync(context, channel.Connection, caller, command) is { } rule)
        {
            return await SshCommandFaults.AnswerScpFaultAsync(channel, context, $"SCP upload {path}", rule, cancellationToken);
        }

        var reader = new ScpChannelReader(channel);
        await channel.WriteAsync(ScpReply.Ok, cancellationToken);
        if (command.IsRecursive)
        {
            return await ReceiveTreeAsync(channel, reader, cancellationToken);
        }

        var (header, lastWriteTime, error) = await ReadHeaderAsync(channel, reader, cancellationToken);
        if (header is not null)
        {
            return await ReceiveAsync(channel, reader, header, lastWriteTime, cancellationToken);
        }

        if (error is not null)
        {
            return await RefuseAsync(channel, path, $"protocol error: {error}", null, cancellationToken);
        }

        context.Log.Note($"SCP upload {path} ended: the client sent no file");

        return 1;
    }

    // Reads T lines, answering each \0, up to the C line; the header, or the protocol error, or
    // neither when the client ended its data first.
    private async Task<(ScpFileHeader? Header, DateTimeOffset? LastWriteTime, string? Error)> ReadHeaderAsync(
        ISshChannelDataStream channel,
        ScpChannelReader reader,
        CancellationToken cancellationToken)
    {
        DateTimeOffset? lastWriteTime = null;
        while (true)
        {
            var (line, tooLong) = await reader.ReadLineAsync(context.Limits.MaxLineBytes, cancellationToken);
            if (line is null)
            {
                return (null, null, tooLong ? "line too long" : null);
            }

            if (!ScpControlLine.TryReadTimes(line, out var time))
            {
                var error = ScpControlLine.ReadFile(line, out var header);

                return (header, lastWriteTime, error.Length == 0 ? null : error);
            }

            lastWriteTime = time;
            await channel.WriteAsync(ScpReply.Ok, cancellationToken);
        }
    }

    private async Task<uint> ReceiveAsync(
        ISshChannelDataStream channel,
        ScpChannelReader reader,
        ScpFileHeader header,
        DateTimeOffset? lastWriteTime,
        CancellationToken cancellationToken)
    {
        var target = ResolveTarget(new ScpTarget(command.Path, path, null, PathIsDirectory: false), header.Name);
        try
        {
            var refusal = RefusalBeforeOpening(target);
            if (refusal is not null)
            {
                return await RefuseAsync(channel, target.Rendered, refusal.Value.Line, refusal.Value.Reason, cancellationToken);
            }

            return await OpenAndReceiveAsync(channel, reader, header, lastWriteTime, target, cancellationToken);
        }
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException)
        {
            return await RefuseAfterFailureAsync(channel, target.Rendered, $"{target.Rendered}: write error", failure, cancellationToken);
        }
    }

    // Decision 4's checks that need no upload opened, in its order.
    private (string Line, string? Reason)? RefusalBeforeOpening(ScpTarget target)
    {
        if (!store.ExposureOptions.AllowUploads)
        {
            return ($"{target.Rendered}: Permission denied", "uploads are off (--allow-uploads)");
        }

        if (target.Mapping is null)
        {
            return ($"{target.Rendered}: No such file or directory", "answered as absent");
        }

        return command.TargetIsDirectory && !target.PathIsDirectory ? ($"{path}: Not a directory", null) : null;
    }

    private async Task<uint> OpenAndReceiveAsync(
        ISshChannelDataStream channel,
        ScpChannelReader reader,
        ScpFileHeader header,
        DateTimeOffset? lastWriteTime,
        ScpTarget target,
        CancellationToken cancellationToken)
    {
        var (opened, refusal) = await OpenCheckedAsync(target, header.Size, cancellationToken);
        await using var session = opened;
        if (session is null)
        {
            return await RefuseAsync(channel, target.Rendered, refusal!.Value.Line, refusal.Value.Reason, cancellationToken);
        }

        await channel.WriteAsync(ScpReply.Ok, cancellationToken);
        if (!await ReceiveBytesAsync(reader, session, header.Size, target, cancellationToken))
        {
            return 1;
        }

        return await CommitAsync(channel, reader, session, header, lastWriteTime, target, cancellationToken);
    }

    // Opens the upload and holds the size to --max-filesize: the session, or the refusal.
    private async Task<(ContentUploadSession? Session, (string Line, string? Reason)? Refusal)> OpenCheckedAsync(ScpTarget target, long size, CancellationToken cancellationToken)
    {
        var opening = await store.OpenUploadAsync(target.Mapping!, ReplacingOrCreating, cancellationToken);
        if (opening.Session is null)
        {
            return (null, ($"{target.Rendered}: {Refusal(opening.Result)}", null));
        }

        var maxUploadBytes = store.ExposureOptions.MaxUploadBytes;
        if (maxUploadBytes > 0 && size > maxUploadBytes)
        {
            await opening.Session.DisposeAsync();

            return (null, ($"{target.Rendered}: File too large", "past --max-filesize"));
        }

        // BL-2544: libssh2 acts on a refusal that comes before the data, not on one at the commit.
        if (await opening.Session.RefuseIfOutOfSpaceAsync(cancellationToken))
        {
            await opening.Session.DisposeAsync();

            return (null, ($"{target.Rendered}: No space left on device", "refused by an out-of-space fault rule"));
        }

        return (opening.Session, null);
    }
    private static string Refusal(ContentUploadOpeningResult result) => result switch
    {
        ContentUploadOpeningResult.NoSuchDirectory => "No such file or directory",
        ContentUploadOpeningResult.IsADirectory => "Is a directory",
        _ => "Permission denied",
    };

    private async Task<bool> ReceiveBytesAsync(ScpChannelReader reader, ContentUploadSession session, long size, ScpTarget target, CancellationToken cancellationToken)
    {
        var buffer = new byte[ChunkBytes];
        long received = 0;
        while (received < size)
        {
            var count = await reader.ReadAsync(buffer.AsMemory(0, (int)Math.Min(ChunkBytes, size - received)), cancellationToken);
            if (count == 0)
            {
                context.Log.Note($"SCP upload {target.Rendered} abandoned after {received} of {size} bytes");

                return false;
            }

            // The size is within --max-filesize, so the session never ends as too large.
            await session.WriteAtAsync(received, buffer.AsMemory(0, count), cancellationToken);
            received += count;
        }

        return true;
    }

    private async Task<uint> CommitAsync(
        ISshChannelDataStream channel,
        ScpChannelReader reader,
        ContentUploadSession session,
        ScpFileHeader header,
        DateTimeOffset? lastWriteTime,
        ScpTarget target,
        CancellationToken cancellationToken)
    {
        if (await session.CommitAsync(cancellationToken) != ContentUploadResult.Written)
        {
            return await RefuseAsync(channel, target.Rendered, $"{target.Rendered}: write error", "the target can no longer take a file", cancellationToken);
        }

        FinishCommittedFile(header, lastWriteTime, target);

        // libssh2 sends only EOF after the data; OpenSSH's client sends a \0.
        var next = await reader.ReadByteAsync(cancellationToken);
        if (next > 0)
        {
            context.Log.Note($"SCP upload {target.Rendered} ended: the client sent byte 0x{next:X2} after the data");

            return 1;
        }

        await channel.WriteAsync(ScpReply.Ok, cancellationToken);

        return 0;
    }

    // Applies a T line's time under -p to a file just committed, and notes the file.
    private void FinishCommittedFile(ScpFileHeader header, DateTimeOffset? lastWriteTime, ScpTarget target)
    {
        var timeSet = command.PreservesTimes && lastWriteTime is not null;
        if (timeSet)
        {
            // The file was committed a moment ago, so it is there to take the time.
            store.SetLastWriteTime(target.Mapping!, lastWriteTime!.Value);
        }

        context.Log.Note($"SCP upload {target.Rendered}: received {header.Size} bytes, mode {header.Mode} not kept{(timeSet ? ", modification time set" : string.Empty)}");
    }

    // The entry is <base>/<name> when the base is a directory a D line entered or names an
    // existing directory, else the base itself.
    private ScpTarget ResolveTarget(ScpTarget parent, string name)
    {
        var mapping = SshContentPath.Map(store, caller, Encoding.UTF8.GetBytes(parent.Path), out var canonical);
        if (!parent.PathIsDirectory && (mapping is null || store.GetEntryKind(mapping) != ContentEntryKind.Directory))
        {
            return new ScpTarget(parent.Path, parent.Rendered, mapping, PathIsDirectory: false);
        }

        var joined = canonical!.TrimEnd('/') + "/" + name;
        var separator = parent.Path.EndsWith('/') ? string.Empty : "/";
        var rendered = parent.Rendered + separator + SshLogText.Render(Encoding.UTF8.GetBytes(name));

        return new ScpTarget(joined, rendered, SshContentPath.Map(store, caller, Encoding.UTF8.GetBytes(joined), out _), PathIsDirectory: true);
    }

    // The cause is the operator's: only the fixed line is written to the client.
    private Task<uint> RefuseAfterFailureAsync(ISshChannelDataStream channel, string subject, string line, Exception cause, CancellationToken cancellationToken) =>
        RefuseAsync(channel, subject, line, cause.Message, cancellationToken);

    private async Task<uint> RefuseAsync(ISshChannelDataStream channel, string subject, string line, string? detail, CancellationToken cancellationToken)
    {
        var because = detail is null ? string.Empty : ": " + detail;
        context.Log.Note($"SCP upload {subject} refused: {line}{because}");
        await channel.WriteAsync(ScpReply.Error(line), cancellationToken);

        return 1;
    }

    // Path is the path as it is mapped, Rendered as it is sent and noted; PathIsDirectory is
    // whether the entry was resolved inside a directory.
    private sealed record ScpTarget(string Path, string Rendered, ContentPathMapping? Mapping, bool PathIsDirectory);
}
