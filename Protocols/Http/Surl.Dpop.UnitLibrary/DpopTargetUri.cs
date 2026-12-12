using System.Text;

namespace Surl.Dpop;

/// <summary>
/// Compares a proof's <c>htu</c> with the request's URI after the syntax-based and scheme-based normalization RFC 9449 section 4.3
/// asks for (RFC 3986 sections 6.2.2 and 6.2.3): lower-case scheme and host, the default port dropped, an empty path as
/// <c>/</c>, percent-encodings of unreserved characters decoded and the rest upper-cased, dot segments removed.
/// </summary>
internal static class DpopTargetUri
{
    internal static bool Matches(string htu, string scheme, string authority, string target)
    {
        return TryNormalizeAbsolute(htu, out var claimed) && claimed == Normalize(scheme, authority, target);
    }

    private static bool TryNormalizeAbsolute(string uri, out string normalized)
    {
        var withoutQuery = CutAt(CutAt(uri, '#'), '?');
        var schemeEnd = withoutQuery.IndexOf("://", StringComparison.Ordinal);
        normalized = string.Empty;

        if (schemeEnd <= 0)
        {
            return false;
        }

        var rest = withoutQuery[(schemeEnd + 3)..];
        var pathStart = rest.IndexOf('/');
        var authority = pathStart < 0 ? rest : rest[..pathStart];
        var path = pathStart < 0 ? string.Empty : rest[pathStart..];
        normalized = Normalize(withoutQuery[..schemeEnd], authority, path);

        return true;
    }

    private static string Normalize(string scheme, string authority, string target)
    {
        var lowerScheme = scheme.ToLowerInvariant();
        var path = NormalizePath(CutAt(CutAt(target, '#'), '?'));

        return lowerScheme + "://" + NormalizeAuthority(lowerScheme, authority.ToLowerInvariant()) + path;
    }

    private static string CutAt(string text, char separator)
    {
        var index = text.IndexOf(separator);

        return index < 0 ? text : text[..index];
    }

    private static string NormalizeAuthority(string scheme, string authority)
    {
        var colon = authority.LastIndexOf(':');

        if (colon <= authority.LastIndexOf(']'))
        {
            return authority;
        }

        var port = authority[(colon + 1)..];

        return (scheme, port) is (_, "") or ("http", "80") or ("https", "443") ? authority[..colon] : authority;
    }

    private static string NormalizePath(string path)
    {
        if (path.Length == 0)
        {
            return "/";
        }

        var decoded = NormalizePercentEncodings(path);

        return decoded[0] == '/' ? RemoveDotSegments(decoded) : decoded;
    }

    private static string NormalizePercentEncodings(string path)
    {
        var result = new StringBuilder(path.Length);

        for (var index = 0; index < path.Length; index++)
        {
            if (path[index] == '%' && index + 2 < path.Length && IsHex(path[index + 1]) && IsHex(path[index + 2]))
            {
                AppendEncoding(result, path.AsSpan(index + 1, 2));
                index += 2;
            }
            else
            {
                result.Append(path[index]);
            }
        }

        return result.ToString();
    }

    private static void AppendEncoding(StringBuilder result, ReadOnlySpan<char> hex)
    {
        var character = (char)Convert.ToInt32(hex.ToString(), 16);

        if (char.IsAsciiLetterOrDigit(character) || "-._~".Contains(character))
        {
            result.Append(character);
        }
        else
        {
            result.Append('%').Append(hex.ToString().ToUpperInvariant());
        }
    }

    private static bool IsHex(char character)
    {
        return char.IsAsciiHexDigit(character);
    }

    private static string RemoveDotSegments(string path)
    {
        var segments = path.Split('/');
        var output = new List<string>();

        for (var index = 1; index < segments.Length; index++)
        {
            var segment = segments[index];
            var isDotSegment = segment is "." or "..";

            if (segment == ".." && output.Count > 0)
            {
                output.RemoveAt(output.Count - 1);
            }

            if (!isDotSegment || index == segments.Length - 1)
            {
                output.Add(isDotSegment ? string.Empty : segment);
            }
        }

        return "/" + string.Join('/', output);
    }
}
