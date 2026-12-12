using System.Buffers.Binary;

namespace Surl.PrivacyPass;

/// <summary>The type 1 <c>TokenRequest</c> (RFC 9578 section 5.1): <c>token_type</c> 0x0001, <c>truncated_token_key_id</c> and the 49-byte <c>blinded_msg</c>.</summary>
public sealed class VoprfTokenRequest
{
    private readonly byte[] _blindedMessage;

    /// <summary>Makes a request.</summary>
    /// <param name="truncatedTokenKeyId">The last byte of the token key's ID.</param>
    /// <param name="blindedMessage">49 bytes.</param>
    /// <exception cref="ArgumentException">The blinded message is not 49 bytes.</exception>
    public VoprfTokenRequest(byte truncatedTokenKeyId, ReadOnlySpan<byte> blindedMessage)
    {
        if (blindedMessage.Length != VoprfTokenFormat.ElementLength)
        {
            throw new ArgumentException("A blinded message is 49 bytes.", nameof(blindedMessage));
        }

        TruncatedTokenKeyId = truncatedTokenKeyId;
        _blindedMessage = blindedMessage.ToArray();
    }

    /// <summary>The <c>truncated_token_key_id</c>.</summary>
    public byte TruncatedTokenKeyId { get; }

    /// <summary>The <c>blinded_msg</c>.</summary>
    public ReadOnlySpan<byte> BlindedMessage => _blindedMessage;

    /// <summary>Reads a request.</summary>
    /// <param name="bytes">The request body.</param>
    /// <param name="request">The request, or null.</param>
    /// <returns><see cref="IssuanceFault.None" />, <see cref="IssuanceFault.TruncatedRequest" /> for a wrong length or <see cref="IssuanceFault.UnsupportedType" /> for another type.</returns>
    public static IssuanceFault TryParse(ReadOnlySpan<byte> bytes, out VoprfTokenRequest? request)
    {
        request = null;
        if (bytes.Length != VoprfTokenFormat.TokenRequestLength)
        {
            return IssuanceFault.TruncatedRequest;
        }

        if (BinaryPrimitives.ReadUInt16BigEndian(bytes) != VoprfTokenFormat.TokenType)
        {
            return IssuanceFault.UnsupportedType;
        }

        request = new VoprfTokenRequest(bytes[sizeof(ushort)], bytes[(sizeof(ushort) + sizeof(byte))..]);

        return IssuanceFault.None;
    }

    /// <summary>Writes the request.</summary>
    /// <returns>52 bytes.</returns>
    public byte[] Encode()
    {
        var bytes = new byte[VoprfTokenFormat.TokenRequestLength];
        BinaryPrimitives.WriteUInt16BigEndian(bytes, VoprfTokenFormat.TokenType);
        bytes[sizeof(ushort)] = TruncatedTokenKeyId;
        _blindedMessage.CopyTo(bytes, sizeof(ushort) + sizeof(byte));

        return bytes;
    }
}
