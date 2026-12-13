using System.Security.Cryptography;

namespace Surl.Protocol.Http;

/// <summary>
/// The tus checksum extension's <c>Upload-Checksum</c> field: an algorithm name, a space and the base64 digest of the
/// <c>PATCH</c> body (https://tus.io/protocols/resumable-upload, Checksum). Only <c>sha1</c>, the one algorithm the text
/// says a server must support, is offered.
/// </summary>
internal static class TusChecksum
{
    /// <summary>The value of <c>Tus-Checksum-Algorithm</c>: every algorithm the server supports, comma-separated.</summary>
    public const string SupportedAlgorithms = "sha1";

    private const int Sha1ByteCount = 20;

    /// <summary>Reads the field.</summary>
    /// <param name="field">The field's value, or <see langword="null"/> when the request has none.</param>
    /// <param name="expectedDigest">The digest the client declared, or <see langword="null"/> when there is no field.</param>
    /// <returns><see langword="false"/> when the field is malformed or names an algorithm the server does not support.</returns>
    public static bool TryRead(string? field, out byte[]? expectedDigest)
    {
        expectedDigest = null;
        if (field is null)
        {
            return true;
        }

        var parts = field.Split(' ');
        var digest = new byte[Sha1ByteCount];
        if (parts.Length != 2 || parts[0] != SupportedAlgorithms || !Convert.TryFromBase64String(parts[1], digest, out var written) || written != Sha1ByteCount)
        {
            return false;
        }

        expectedDigest = digest;

        return true;
    }

    /// <summary>Whether the bytes hash to the digest the client declared.</summary>
    /// <param name="expectedDigest">What <see cref="TryRead"/> returned.</param>
    /// <param name="content">The body's bytes.</param>
    /// <returns><see langword="true"/> when they match.</returns>
    public static bool Matches(byte[] expectedDigest, byte[] content) =>
        CryptographicOperations.FixedTimeEquals(SHA1.HashData(content), expectedDigest);
}
