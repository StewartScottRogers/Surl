using System.Text;
using Surl.Content;

namespace Surl.Protocol.Http;

/// <summary>
/// The HTML index <c>--list-directories</c> answers a directory with (ADR-0006, amendment 8):
/// one link per entry, in the content store's order, a directory's ending in <c>/</c>, and no
/// path, size or time. An entry's name is untrusted: its link is the name percent-encoded as
/// UTF-8, every character but the unreserved ones (RFC 3986), and its text the name with the
/// characters HTML reads as markup written as references.
/// </summary>
internal static class HttpDirectoryIndex
{
    public const string ContentType = "text/html; charset=utf-8";

    public static byte[] Of(IReadOnlyList<ContentDirectoryEntry> entries)
    {
        var html = new StringBuilder("<!DOCTYPE html>\n<html>\n<head>\n<meta charset=\"utf-8\">\n<title>Index</title>\n</head>\n<body>\n<ul>\n");
        foreach (var entry in entries)
        {
            var slash = entry.Kind == ContentEntryKind.Directory ? "/" : string.Empty;
            html.Append("<li><a href=\"").Append(Uri.EscapeDataString(entry.Name)).Append(slash).Append("\">").Append(HtmlText(entry.Name)).Append(slash).Append("</a></li>\n");
        }

        return Encoding.UTF8.GetBytes(html.Append("</ul>\n</body>\n</html>\n").ToString());
    }

    private static string HtmlText(string text) => text
        .Replace("&", "&amp;", StringComparison.Ordinal)
        .Replace("<", "&lt;", StringComparison.Ordinal)
        .Replace(">", "&gt;", StringComparison.Ordinal)
        .Replace("\"", "&quot;", StringComparison.Ordinal)
        .Replace("'", "&#39;", StringComparison.Ordinal);
}
