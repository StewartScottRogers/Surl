using System.Security.Cryptography;
using System.Text;
using Surl.Jose;

namespace Surl.OpenIdProvider;

/// <summary>
/// Proof Key for Code Exchange (RFC 7636): what a challenge and a verifier may look like, and whether a verifier proves a challenge.
/// </summary>
internal static class Pkce
{
    /// <summary>The method that hashes the verifier (RFC 7636 section 4.2).</summary>
    public const string S256 = "S256";

    /// <summary>The method that sends the verifier as the challenge (RFC 7636 section 4.2).</summary>
    public const string Plain = "plain";

    private const int MinimumLength = 43;
    private const int MaximumLength = 128;

    /// <summary>
    /// Says whether text can be a <c>code_verifier</c> or a <c>code_challenge</c>: 43 to 128 unreserved characters
    /// (RFC 7636 sections 4.1 and 4.2).
    /// </summary>
    /// <param name="text">The text.</param>
    /// <returns><see langword="true"/> when the length and every character are allowed.</returns>
    public static bool IsWellFormed(string text) =>
        text.Length is >= MinimumLength and <= MaximumLength && text.All(IsUnreserved);

    /// <summary>
    /// Says whether a verifier proves a challenge (RFC 7636 section 4.6), comparing in constant time.
    /// </summary>
    /// <param name="verifier">The <c>code_verifier</c> presented.</param>
    /// <param name="challenge">The <c>code_challenge</c> stored with the code.</param>
    /// <param name="method"><c>S256</c> or <c>plain</c>.</param>
    /// <returns><see langword="true"/> when they match.</returns>
    public static bool Verifies(string verifier, string challenge, string method)
    {
        var derived = method == S256 ? Challenge(verifier) : verifier;

        return CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(derived), Encoding.ASCII.GetBytes(challenge));
    }

    /// <summary>
    /// Derives the S256 challenge of a verifier: the base64url of its SHA-256 (RFC 7636 section 4.2).
    /// </summary>
    /// <param name="verifier">The verifier.</param>
    /// <returns>The challenge.</returns>
    public static string Challenge(string verifier) => Base64Url.Encode(SHA256.HashData(Encoding.ASCII.GetBytes(verifier)));

    private static bool IsUnreserved(char character) =>
        character is (>= 'A' and <= 'Z') or (>= 'a' and <= 'z') or (>= '0' and <= '9') or '-' or '.' or '_' or '~';
}
