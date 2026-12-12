using System.Text;

namespace Surl.OpenIdProvider;

/// <summary>
/// Reads an HTTP Basic <c>Authorization</c> field (RFC 7617).
/// </summary>
internal static class BasicAuthorization
{
    /// <summary>
    /// Splits a Basic credential at its first colon.
    /// </summary>
    /// <param name="authorization">The whole field value.</param>
    /// <returns>The user id and password as sent, or <see langword="null"/> when it is not a well-formed Basic credential.</returns>
    public static (string UserId, string Password)? Read(string authorization)
    {
        const string scheme = "Basic ";
        if (!authorization.StartsWith(scheme, StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        var encoded = authorization[scheme.Length..].Trim();
        var decoded = new byte[encoded.Length];
        if (!Convert.TryFromBase64String(encoded, decoded, out var length))
        {
            return null;
        }

        var userPass = Encoding.UTF8.GetString(decoded, 0, length);
        var colon = userPass.IndexOf(':', StringComparison.Ordinal);

        return colon < 0 ? null : (userPass[..colon], userPass[(colon + 1)..]);
    }
}
