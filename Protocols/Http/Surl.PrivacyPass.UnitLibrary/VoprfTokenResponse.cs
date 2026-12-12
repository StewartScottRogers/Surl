namespace Surl.PrivacyPass;

/// <summary>The type 1 <c>TokenResponse</c> (RFC 9578 section 5.2): the 49-byte <c>evaluate_msg</c> and the 96-byte <c>evaluate_proof</c>.</summary>
public sealed class VoprfTokenResponse
{
    private readonly byte[] _bytes;

    private VoprfTokenResponse(byte[] bytes)
    {
        _bytes = bytes;
    }

    /// <summary>The <c>evaluate_msg</c>.</summary>
    public ReadOnlySpan<byte> EvaluatedElement => _bytes.AsSpan(0, VoprfTokenFormat.ElementLength);

    /// <summary>The <c>evaluate_proof</c>.</summary>
    public ReadOnlySpan<byte> Proof => _bytes.AsSpan(VoprfTokenFormat.ElementLength);

    /// <summary>Reads a response of exactly 145 bytes.</summary>
    /// <param name="bytes">The response body.</param>
    /// <param name="response">The response, or null.</param>
    /// <returns>True when the length is 145.</returns>
    public static bool TryParse(ReadOnlySpan<byte> bytes, out VoprfTokenResponse? response)
    {
        response = bytes.Length == VoprfTokenFormat.TokenResponseLength ? new VoprfTokenResponse(bytes.ToArray()) : null;

        return response is not null;
    }

    /// <summary>Writes the response.</summary>
    /// <returns>145 bytes.</returns>
    public byte[] Encode() => (byte[])_bytes.Clone();
}
