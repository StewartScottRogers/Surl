using Surl.Content;

namespace Surl.Protocol.Ssh;

/// <summary>
/// The links a peer makes, which the content store keeps as records and follows itself
/// (ADR-0242): <c>SYMLINK</c>, <c>READLINK</c>, <c>LSTAT</c> and a link's names in a listing.
/// </summary>
internal sealed partial class SftpSession
{
    // Decision 7's answer for each link the store does not make. LinksOff is answered before the
    // store is asked.
    private static readonly Dictionary<ContentLinkResult, (SftpStatusCode Code, string Message, string? Reason)> LinkRefusals = new()
    {
        [ContentLinkResult.NotPermitted] = (SftpStatusCode.PermissionDenied, "Permission denied", "not permitted there"),
        [ContentLinkResult.NoSuchDirectory] = (SftpStatusCode.NoSuchFile, "No such file", "no such directory"),
        [ContentLinkResult.Exists] = (SftpStatusCode.Failure, "File already exists", null),
        [ContentLinkResult.RefusedTarget] = (SftpStatusCode.PermissionDenied, "Permission denied", "refused target"),
        [ContentLinkResult.TooManyLinks] = (SftpStatusCode.Failure, "Too many links", "too many links"),
    };

    // ADR-0242 decisions 3 and 7: the target first, then the link's path (OpenSSH's order).
    private byte[] AnswerSymbolicLink(SftpRequest request)
    {
        if (!store.ExposureOptions.AllowPeerLinks)
        {
            return Refuse(request, LinkPathSubject(request), SftpStatusCode.OperationUnsupported, "Symbolic links cannot be created", "peer links are off (--allow-peer-links)");
        }

        var target = request.ReadString();
        var path = request.ReadString();
        request.RequireEnd();
        var subject = Render(path);
        if (!store.ExposureOptions.AllowUploads)
        {
            return UploadsOff(request, subject);
        }

        if (Map(path, out _) is not { } mapping)
        {
            return Absent(request, subject);
        }

        var made = store.CreateLink(mapping, target.Span);
        if (made == ContentLinkResult.Created)
        {
            return Succeed(request, subject);
        }

        var (code, message, reason) = LinkRefusals[made];

        return Refuse(request, subject, code, message, reason);
    }

    // The link path a note names when the request is refused unread: empty when it does not parse.
    private static string LinkPathSubject(SftpRequest request)
    {
        try
        {
            request.ReadString();

            return Render(request.ReadString());
        }
        catch (SshDisconnectRequiredException)
        {
            return string.Empty;
        }
    }

    // LSTAT: a link itself, anything else as STAT answers it.
    private byte[] AnswerLinkStat(SftpRequest request)
    {
        var path = request.ReadString();
        request.RequireEnd();
        var mapping = Map(path, out _);

        return LinkAt(mapping) is { } link
            ? SftpReply.LinkAttributes(request.Id, link)
            : AttributesAt(request, path, mapping);
    }

    // READLINK: the kept target, a path the client can ask for and never a host's.
    private byte[] AnswerReadLink(SftpRequest request)
    {
        var path = request.ReadString();
        request.RequireEnd();
        var mapping = Map(path, out _);
        if (mapping is not null && store.ReadPeerLinkTarget(mapping) is { } target)
        {
            return SftpReply.RealPath(request.Id, target);
        }

        return StatusAt(mapping) is null
            ? Absent(request, Render(path))
            : Refuse(request, Render(path), SftpStatusCode.Failure, "Not a symbolic link");
    }

    // The link a mapping's last segment names; null when it names none.
    private ContentDirectoryEntry? LinkAt(ContentPathMapping? mapping) =>
        mapping is null ? null : store.GetPeerLinkStatus(mapping);

    // A listing carries each link as its target; READDIR names the link instead, dangling ones too.
    private List<ContentDirectoryEntry> WithLinksAsLinks(ContentPathMapping mapping, IReadOnlyList<ContentDirectoryEntry> entries, CancellationToken cancellationToken) =>
        [.. entries
            .Where(entry => !entry.IsPeerLink)
            .Concat(store.ListPeerLinks(mapping, cancellationToken))
            .OrderBy(entry => entry.Name, StringComparer.Ordinal)];
}
