namespace Surl.PrivacyPass;

/// <summary>The type 2 <c>TokenResponse</c> (RFC 9578 section 6.2): the 256-byte <c>blind_sig</c> and nothing else.</summary>
public sealed class TokenResponse
{
    private readonly byte[] _blindSignature;

    private TokenResponse(byte[] blindSignature)
    {
        _blindSignature = blindSignature;
    }

    /// <summary>The <c>blind_sig</c>.</summary>
    public ReadOnlySpan<byte> BlindSignature => _blindSignature;

    /// <summary>Reads a response of exactly 256 bytes.</summary>
    /// <param name="bytes">The response body.</param>
    /// <param name="response">The response, or null.</param>
    /// <returns>True when the length is 256.</returns>
    public static bool TryParse(ReadOnlySpan<byte> bytes, out TokenResponse? response)
    {
        response = bytes.Length == BlindRsaTokenFormat.TokenResponseLength ? new TokenResponse(bytes.ToArray()) : null;
        return response is not null;
    }

    /// <summary>Writes the response.</summary>
    /// <returns>256 bytes.</returns>
    public byte[] Encode() => (byte[])_blindSignature.Clone();
}
