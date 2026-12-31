using System.Globalization;
using System.Text;
using Surl.Content;

namespace Surl.Protocol.Ftp;

/// <summary>
/// The <c>SITE</c> words (ADR-0241 decisions 4 and 5): <c>CHMOD</c>, <c>CHOWN</c>, <c>CHGRP</c>,
/// <c>UTIME</c> and <c>HELP</c>, each only with <c>--allow-uploads</c>. Owners and groups are the
/// content store's own record and grant nothing.
/// </summary>
internal sealed partial class FtpCommandResponder
{
    private const string SiteHelp = "200 CHMOD CHGRP CHOWN HELP UTIME";

    private static readonly string[] SiteUtimeFormats = ["yyyyMMddHHmm", "yyyyMMddHHmmss"];

    // Every other word is refused, naming the word the client sent.
    private string AnswerSite(byte[] argument)
    {
        var (word, rest) = SplitAtFirstSpace(argument);

        return Encoding.ASCII.GetString(word).ToUpperInvariant() switch
        {
            "CHMOD" => AnswerSiteChmod(rest),
            "CHOWN" => AnswerSiteChown(rest),
            "CHGRP" => AnswerSiteChgrp(rest),
            "UTIME" => AnswerSiteUtime(rest),
            "HELP" => SiteHelp,
            _ => $"504 SITE {FtpPath.ToReplyText(word)} is not supported",
        };
    }

    // SITE CHMOD <mode> <path>: the store keeps one permission, the read-only mark, so only a
    // mode without the owner write bit changes anything, and no mode lifts the mark.
    private string AnswerSiteChmod(byte[] modeAndPath)
    {
        var (mode, path) = SplitAtFirstSpace(modeAndPath);
        if (!IsOctalMode(mode) || path.Length == 0)
        {
            return SyntaxError;
        }

        if (ResolveMapped(path) is not { } target || contentStore.GetEntryKind(target.Mapping) == ContentEntryKind.None)
        {
            return NoSuchFile;
        }

        return KeepsOwnerWriteBit(mode)
            ? SiteSucceeded("CHMOD")
            : SiteChangeReply("CHMOD", contentStore.MarkFileReadOnly(target.Mapping));
    }

    // SITE CHOWN <uid>[:<gid>] <path>: a group not named is kept.
    private string AnswerSiteChown(byte[] idsAndPath)
    {
        var (ids, path) = SplitAtFirstSpace(idsAndPath);
        var colon = Array.IndexOf(ids, (byte)':');
        var ownerId = ParseId(colon < 0 ? ids : ids[..colon]);
        var groupId = colon < 0 ? null : ParseId(ids[(colon + 1)..]);
        if (ownerId is not { } owner || (colon >= 0 && groupId is null) || path.Length == 0)
        {
            return SyntaxError;
        }

        return SetOwnersReply("CHOWN", path, status => (owner, groupId ?? status.GroupId));
    }

    // SITE CHGRP <gid> <path>: the owner is kept.
    private string AnswerSiteChgrp(byte[] idAndPath)
    {
        var (id, path) = SplitAtFirstSpace(idAndPath);
        if (ParseId(id) is not { } groupId || path.Length == 0)
        {
            return SyntaxError;
        }

        return SetOwnersReply("CHGRP", path, status => (status.OwnerId, groupId));
    }

    // SITE UTIME <yyyyMMddHHmm[ss]> <path>: the entry's last write time, UTC.
    private string AnswerSiteUtime(byte[] timeAndPath)
    {
        var (time, path) = SplitAtFirstSpace(timeAndPath);
        if (ParseUtimeTime(time) is not { } lastWriteTime || path.Length == 0)
        {
            return SyntaxError;
        }

        return FindSiteEntry(path) is { } entry
            ? SiteChangeReply("UTIME", contentStore.SetLastWriteTime(entry.Mapping, lastWriteTime))
            : NoSuchFile;
    }

    private string SetOwnersReply(string word, byte[] path, Func<ContentEntryStatus, (uint OwnerId, uint GroupId)> change)
    {
        if (FindSiteEntry(path) is not { } entry)
        {
            return NoSuchFile;
        }

        var (ownerId, groupId) = change(entry.Status);
        return SiteChangeReply(word, contentStore.SetOwner(entry.Mapping, ownerId, groupId));
    }

    private (ContentPathMapping Mapping, ContentEntryStatus Status)? FindSiteEntry(byte[] path) =>
        ResolveMapped(path) is { } target && contentStore.GetEntryStatus(target.Mapping) is { } status
            ? (target.Mapping, status)
            : null;

    private static string SiteSucceeded(string word) => $"200 SITE {word} command successful";

    private static string SiteChangeReply(string word, ContentChangeResult result) => result switch
    {
        ContentChangeResult.Done => SiteSucceeded(word),
        ContentChangeResult.Absent => NoSuchFile,
        _ => NotPermitted,
    };

    private static uint? ParseId(byte[] id) =>
        uint.TryParse(Encoding.Latin1.GetString(id), NumberStyles.None, CultureInfo.InvariantCulture, out var parsed)
            ? parsed
            : null;

    // Nothing before 1970: a file system cannot hold every earlier time (NTFS none before 1601),
    // and SFTP's ATTRS start there too.
    private static DateTimeOffset? ParseUtimeTime(byte[] time) =>
        DateTimeOffset.TryParseExact(
            Encoding.Latin1.GetString(time),
            SiteUtimeFormats,
            CultureInfo.InvariantCulture,
            DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal,
            out var parsed) && parsed >= DateTimeOffset.UnixEpoch
            ? parsed
            : null;

    private static bool IsOctalMode(byte[] mode) =>
        mode.Length is >= 1 and <= 4 && !mode.AsSpan().ContainsAnyExceptInRange((byte)'0', (byte)'7');

    // The owner's digit is the third from the end, and its 2 is the write bit; a mode shorter
    // than three digits has no owner bits at all.
    private static bool KeepsOwnerWriteBit(byte[] mode) =>
        mode.Length >= 3 && ((mode[^3] - '0') & 2) != 0;

    private static (byte[] Before, byte[] After) SplitAtFirstSpace(byte[] bytes)
    {
        var space = Array.IndexOf(bytes, (byte)' ');

        return space < 0 ? (bytes, []) : (bytes[..space], bytes[(space + 1)..]);
    }
}
