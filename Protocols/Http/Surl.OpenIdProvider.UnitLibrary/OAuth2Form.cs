namespace Surl.OpenIdProvider;

/// <summary>
/// The <c>application/x-www-form-urlencoded</c> encoding RFC 6749 appendix B names for request bodies and
/// for the Basic user id and password of section 2.3.1.
/// </summary>
internal static class OAuth2Form
{
    /// <summary>
    /// Reads a body into its parameters.
    /// </summary>
    /// <param name="body">The body text.</param>
    /// <returns>The parameters, or <see langword="null"/> when one is repeated (RFC 6749 section 3.2).</returns>
    public static Dictionary<string, string>? Parse(string body)
    {
        var parameters = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var pair in body.Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var separator = pair.IndexOf('=', StringComparison.Ordinal);
            var name = Decode(separator < 0 ? pair : pair[..separator]);
            var value = separator < 0 ? string.Empty : Decode(pair[(separator + 1)..]);
            if (!parameters.TryAdd(name, value))
            {
                return null;
            }
        }

        return parameters;
    }

    /// <summary>
    /// Decodes one form-urlencoded component: <c>+</c> is a space and <c>%XX</c> a byte.
    /// </summary>
    /// <param name="component">The encoded text.</param>
    /// <returns>The decoded text.</returns>
    public static string Decode(string component) => Uri.UnescapeDataString(component.Replace('+', ' '));
}
