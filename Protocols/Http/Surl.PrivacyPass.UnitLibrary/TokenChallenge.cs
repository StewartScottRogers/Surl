using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;

namespace Surl.PrivacyPass;

/// <summary>
/// The default <c>TokenChallenge</c> of RFC 9577 section 2.1.1: a 2-byte <c>token_type</c>, an <c>issuer_name</c> and an
/// <c>origin_info</c> each behind a 2-byte length, and a <c>redemption_context</c> of 0 or 32 bytes behind a 1-byte length.
/// </summary>
public sealed class TokenChallenge
{
    /// <summary>The length of a non-empty <c>redemption_context</c>.</summary>
    public const int RedemptionContextLength = 32;

    private readonly byte[] _redemptionContext;

    /// <summary>Makes a challenge.</summary>
    /// <param name="tokenType">The <c>token_type</c>.</param>
    /// <param name="issuerName">The ASCII issuer name, 1 to 65535 bytes.</param>
    /// <param name="redemptionContext">Empty or 32 bytes.</param>
    /// <param name="originInfo">ASCII, empty or up to 65535 bytes.</param>
    /// <exception cref="ArgumentException">A field is outside what RFC 9577 allows.</exception>
    public TokenChallenge(ushort tokenType, string issuerName, ReadOnlySpan<byte> redemptionContext, string originInfo)
    {
        ArgumentNullException.ThrowIfNull(issuerName);
        ArgumentNullException.ThrowIfNull(originInfo);
        if (!FieldsAreValid(issuerName, redemptionContext.Length, originInfo))
        {
            throw new ArgumentException("The challenge fields are outside RFC 9577 section 2.1.1: an ASCII issuer name of 1 to 65535 bytes, a redemption context of 0 or 32 bytes, ASCII origin info of up to 65535 bytes.");
        }

        TokenType = tokenType;
        IssuerName = issuerName;
        _redemptionContext = redemptionContext.ToArray();
        OriginInfo = originInfo;
    }

    /// <summary>The <c>token_type</c>.</summary>
    public ushort TokenType { get; }

    /// <summary>The <c>issuer_name</c>.</summary>
    public string IssuerName { get; }

    /// <summary>The <c>redemption_context</c>: empty or 32 bytes.</summary>
    public ReadOnlySpan<byte> RedemptionContext => _redemptionContext;

    /// <summary>The <c>origin_info</c>: empty, or origin names separated by commas.</summary>
    public string OriginInfo { get; }

    /// <summary>Reads a challenge, which must use every byte.</summary>
    /// <param name="bytes">The encoded <c>TokenChallenge</c>.</param>
    /// <param name="challenge">The challenge, or null.</param>
    /// <returns>True when the bytes are a well-formed challenge.</returns>
    public static bool TryParse(ReadOnlySpan<byte> bytes, out TokenChallenge? challenge)
    {
        challenge = null;
        var position = sizeof(ushort);
        if (!TryTake(bytes, ref position, sizeof(ushort), out var issuer)
            || !TryTake(bytes, ref position, sizeof(byte), out var context)
            || !TryTake(bytes, ref position, sizeof(ushort), out var origin)
            || position != bytes.Length)
        {
            return false;
        }

        if (issuer.IsEmpty || context.Length is not (0 or RedemptionContextLength) || !Ascii.IsValid(issuer) || !Ascii.IsValid(origin))
        {
            return false;
        }

        challenge = new TokenChallenge(BinaryPrimitives.ReadUInt16BigEndian(bytes), Encoding.ASCII.GetString(issuer), context, Encoding.ASCII.GetString(origin));
        return true;
    }

    /// <summary>Writes the challenge.</summary>
    /// <returns>The <c>TokenChallenge</c> bytes.</returns>
    public byte[] Encode()
    {
        var issuer = Encoding.ASCII.GetBytes(IssuerName);
        var origin = Encoding.ASCII.GetBytes(OriginInfo);
        var bytes = new byte[sizeof(ushort) + sizeof(ushort) + issuer.Length + sizeof(byte) + _redemptionContext.Length + sizeof(ushort) + origin.Length];
        var span = bytes.AsSpan();
        BinaryPrimitives.WriteUInt16BigEndian(span, TokenType);
        span = span[sizeof(ushort)..];
        BinaryPrimitives.WriteUInt16BigEndian(span, (ushort)issuer.Length);
        issuer.CopyTo(span[sizeof(ushort)..]);
        span = span[(sizeof(ushort) + issuer.Length)..];
        span[0] = (byte)_redemptionContext.Length;
        _redemptionContext.CopyTo(span[sizeof(byte)..]);
        span = span[(sizeof(byte) + _redemptionContext.Length)..];
        BinaryPrimitives.WriteUInt16BigEndian(span, (ushort)origin.Length);
        origin.CopyTo(span[sizeof(ushort)..]);
        return bytes;
    }

    /// <summary>The <c>challenge_digest</c> of a token for this challenge: SHA-256 of the encoded challenge.</summary>
    /// <returns>32 bytes.</returns>
    public byte[] ComputeDigest() => SHA256.HashData(Encode());

    private static bool FieldsAreValid(string issuerName, int redemptionContextLength, string originInfo)
    {
        return issuerName.Length is >= 1 and <= ushort.MaxValue
            && originInfo.Length <= ushort.MaxValue
            && redemptionContextLength is 0 or RedemptionContextLength
            && Ascii.IsValid(issuerName)
            && Ascii.IsValid(originInfo);
    }

    private static bool TryTake(ReadOnlySpan<byte> bytes, ref int position, int lengthSize, out ReadOnlySpan<byte> field)
    {
        field = default;
        if (bytes.Length - position < lengthSize)
        {
            return false;
        }

        var length = lengthSize == sizeof(ushort) ? BinaryPrimitives.ReadUInt16BigEndian(bytes[position..]) : bytes[position];
        position += lengthSize;
        if (bytes.Length - position < length)
        {
            return false;
        }

        field = bytes.Slice(position, length);
        position += length;
        return true;
    }
}
