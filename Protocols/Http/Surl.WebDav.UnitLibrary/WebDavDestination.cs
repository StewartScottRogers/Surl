namespace Surl.WebDav;

/// <summary>
/// Reads the <c>Destination</c> (RFC 4918, section 10.3) and <c>Overwrite</c> (section 10.6) fields of a <c>COPY</c> or <c>MOVE</c>.
/// </summary>
internal static class WebDavDestination
{
    /// <summary>
    /// The still percent-encoded path a <c>Destination</c> names on the authority the request was sent to.
    /// </summary>
    /// <remarks>
    /// An absolute path is taken as it is. An absolute <c>http</c> or <c>https</c> URI must name the same authority as
    /// <paramref name="host"/> (default ports ignored, any case), else the destination is on another server (<c>502</c>, section
    /// 9.8.5). Anything else, or a missing field, is <c>400</c>. The query and fragment are cut off.
    /// </remarks>
    /// <param name="field">The <c>Destination</c> field value, or <see langword="null"/>.</param>
    /// <param name="host">The authority the request was sent to, or <see langword="null"/>.</param>
    /// <param name="refusal">The status to answer with when the result is <see langword="null"/>.</param>
    /// <returns>The path; <see langword="null"/> when it cannot be used.</returns>
    public static string? PathOf(string? field, string? host, out int refusal)
    {
        refusal = 400;
        string? value = field?.Trim();
        if (string.IsNullOrEmpty(value))
        {
            return null;
        }

        if (value[0] == '/')
        {
            return WithoutQueryOrFragment(value);
        }

        if (!Uri.TryCreate(value, UriKind.Absolute, out Uri? uri) || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
        {
            return null;
        }

        if (!SameAuthority(uri, host))
        {
            refusal = 502;
            return null;
        }

        int pathStart = value.IndexOf('/', value.IndexOf("://", StringComparison.Ordinal) + 3);
        return pathStart < 0 ? "/" : WithoutQueryOrFragment(value[pathStart..]);
    }

    /// <summary>
    /// Reads an <c>Overwrite</c> field.
    /// </summary>
    /// <param name="field">The field value, or <see langword="null"/> when the request has none, which section 10.6 reads as <c>T</c>.</param>
    /// <returns>Whether an existing destination is replaced; <see langword="null"/> for a value that is neither <c>T</c> nor <c>F</c>.</returns>
    public static bool? OverwriteOf(string? field) =>
        field?.Trim() switch
        {
            null => true,
            { } value when value.Equals("T", StringComparison.OrdinalIgnoreCase) => true,
            { } value when value.Equals("F", StringComparison.OrdinalIgnoreCase) => false,
            _ => null,
        };

    private static bool SameAuthority(Uri destination, string? host) =>
        host is not null
        && Uri.TryCreate(destination.Scheme + "://" + host, UriKind.Absolute, out Uri? requested)
        && string.Equals(requested.Authority, destination.Authority, StringComparison.OrdinalIgnoreCase);

    private static string WithoutQueryOrFragment(string path)
    {
        int end = path.AsSpan().IndexOfAny('?', '#');
        return end < 0 ? path : path[..end];
    }
}
