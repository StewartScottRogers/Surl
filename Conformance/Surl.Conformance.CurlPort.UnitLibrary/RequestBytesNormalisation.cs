using System.Buffers.Binary;
using System.Text;
using System.Text.RegularExpressions;

namespace Surl.Conformance.CurlPort;

/// <summary>
/// ADR-0089 decision 4's rules for the bytes a client sent on one connection, behind
/// <see cref="CurlPortResultNormaliser.NormaliseRequestBytes"/>: the client ports FTP's <c>PORT</c> and
/// <c>EPRT</c> name, the <c>User-Agent:</c> value and DICT's <c>CLIENT</c> text, the <c>Sec-WebSocket-Key:</c> value, the random part of curl's MQTT client identifier, every multipart boundary, Digest's <c>nonce</c> (surl's own, echoed), <c>cnonce</c> and the
/// <c>response</c> computed from it (in a header or a base64 SASL <c>DIGEST-MD5</c> line), and the NTLM
/// client challenge, time stamp and what is derived from them (raw, as SMB carries it, or base64, as HTTP
/// and SASL carry it), and the two NTLMv1 responses of an SMB1 <c>SESSION_SETUP_ANDX</c>.
/// </summary>
internal static class RequestBytesNormalisation
{
    private const RegexOptions Lines = RegexOptions.CultureInvariant | RegexOptions.Multiline;

    private static readonly Regex FtpPortCommand = new(@"^(PORT [0-9]+,[0-9]+,[0-9]+,[0-9]+),[0-9]+,[0-9]+", Lines | RegexOptions.IgnoreCase);

    private static readonly Regex FtpEprtCommand = new(@"^(EPRT \|[0-9]\|[^|\r\n]*\|)[0-9]+\|", Lines | RegexOptions.IgnoreCase);

    private static readonly Regex UserAgentField = new(@"^(User-Agent:[ \t]*)[^\r\n]*", Lines | RegexOptions.IgnoreCase);

    private static readonly Regex WebSocketKeyField = new(@"^(Sec-WebSocket-Key:[ \t]*)[^\r\n]*", Lines | RegexOptions.IgnoreCase);

    // DICT's CLIENT command (RFC 2229 3.6) carries curl's self-identification, "libcurl <version>", as User-Agent does.
    private static readonly Regex DictClientCommand = new(@"^(CLIENT )[^\r\n]*", Lines);

    // An MQTT 3.1.1 CONNECT (section 3.1) whose 12-byte client identifier is curl's: "curl" and 8 random
    // alphanumerics (lib/mqtt.c, MQTT_CLIENTID_LEN), chosen afresh for every connection.
    private static readonly Regex MqttCurlClientId = new(@"(\x00\x04MQTT\x04[\s\S]{3}\x00\x0Ccurl)[A-Za-z0-9]{8}", RegexOptions.CultureInvariant);

    private static readonly Regex Boundary = new("boundary=(\"?)([^\";\\r\\n]+)\\1", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);

    private static readonly Regex DigestCnonce = new("\\b(cnonce=\"?)[^\",\\r\\n]*", RegexOptions.CultureInvariant);

    // \b keeps cnonce out: no word boundary lies between its c and n.
    private static readonly Regex DigestNonce = new("\\b(nonce=\"?)[^\",\\r\\n]*", RegexOptions.CultureInvariant);

    private static readonly Regex DigestResponse = new("\\b(response=\"?)[^\",\\r\\n]*", RegexOptions.CultureInvariant);

    private static readonly Regex Base64Token = new("(?<![A-Za-z0-9+/=])[A-Za-z0-9+/]{20,}={0,2}(?![A-Za-z0-9+/=])", RegexOptions.CultureInvariant);

    private static readonly byte[] NtlmAuthenticateSignature = "NTLMSSP\0\u0003\0\0\0"u8.ToArray();

    // NTLM AUTHENTICATE_MESSAGE (MS-NLMP 2.2.1.3): the six security buffers' offsets in the message.
    private static readonly int[] NtlmSecurityBuffers = [12, 20, 28, 36, 44, 52];

    // LmChallengeResponse, NtChallengeResponse and EncryptedRandomSessionKey: what the client challenge,
    // the time stamp and the random session key decide.
    private static readonly int[] NtlmRandomFields = [12, 20, 52];

    private const int NtlmMicOffset = 72;
    private const int NtlmMicLength = 16;

    // An SMB1 SESSION_SETUP_ANDX request (MS-CIFS 2.2.4.53.1) behind its 4-byte NetBIOS session header
    // (RFC 1002 4.3.1): the 32-byte SMB header, a word count of 13, 26 bytes of parameters (the two
    // password lengths at offsets 47 and 49 of the message), the byte count, then the two passwords at
    // offset 61, which NTLM version 1 fills with its two 24-byte responses to surl's random challenge.
    private const int NetBiosHeaderLength = 4;
    private const int SmbWordCountOffset = 32;
    private const int SmbSessionSetupWordCount = 13;
    private const int SmbOemPasswordLengthOffset = 47;
    private const int SmbUnicodePasswordLengthOffset = 49;
    private const int SmbPasswordsOffset = 61;
    private const int NtlmV1ResponseLength = 24;

    private static readonly byte[] SmbSessionSetupSignature = [0xFF, (byte)'S', (byte)'M', (byte)'B', 0x73];

    public static string Normalise(byte[] requestBytes)
    {
        var bytes = (byte[])requestBytes.Clone();
        ClearNtlmRandomness(bytes);
        ClearSmbNtlmV1Responses(bytes);
        var text = Encoding.Latin1.GetString(bytes);
        text = FtpPortCommand.Replace(text, "$1," + CurlPortResultNormaliser.PortPlaceholder);
        text = FtpEprtCommand.Replace(text, "${1}" + CurlPortResultNormaliser.PortPlaceholder + "|");
        text = UserAgentField.Replace(text, "${1}" + CurlPortResultNormaliser.UserAgentPlaceholder);
        text = WebSocketKeyField.Replace(text, "${1}" + CurlPortResultNormaliser.WebSocketKeyPlaceholder);
        text = DictClientCommand.Replace(text, "${1}" + CurlPortResultNormaliser.UserAgentPlaceholder);
        text = MqttCurlClientId.Replace(text, "${1}" + CurlPortResultNormaliser.MqttClientIdPlaceholder);
        text = Base64Token.Replace(text, NormaliseBase64Token);
        text = NormaliseDigest(text);
        return ReplaceBoundaries(text);
    }

    private static string NormaliseDigest(string text) =>
        DigestNonce.Replace(
            DigestResponse.Replace(
                DigestCnonce.Replace(text, "${1}" + CurlPortResultNormaliser.CnoncePlaceholder),
                "${1}" + CurlPortResultNormaliser.DigestResponsePlaceholder),
            "${1}" + CurlPortResultNormaliser.DigestNoncePlaceholder);

    private static string ReplaceBoundaries(string text)
    {
        foreach (var boundary in Boundary.Matches(text).Select(match => match.Groups[2].Value).Distinct().ToArray())
        {
            text = text.Replace(boundary, CurlPortResultNormaliser.BoundaryPlaceholder, StringComparison.Ordinal);
        }

        return text;
    }

    private static string NormaliseBase64Token(Match token)
    {
        var decoded = new byte[token.Length];
        if (!Convert.TryFromBase64String(token.Value, decoded, out var length))
        {
            return token.Value;
        }

        decoded = decoded[..length];
        if (decoded.AsSpan().StartsWith(NtlmAuthenticateSignature))
        {
            ClearNtlmRandomness(decoded);
            return Convert.ToBase64String(decoded);
        }

        var text = Encoding.Latin1.GetString(decoded);
        return text.Contains("cnonce=", StringComparison.Ordinal)
            ? Convert.ToBase64String(Encoding.Latin1.GetBytes(NormaliseDigest(text)))
            : token.Value;
    }

    // Walks the NetBIOS session messages from the first byte, so bytes a client merely uploads are never
    // read as a message: a connection that does not start with one is not SMB's.
    private static void ClearSmbNtlmV1Responses(byte[] bytes)
    {
        var at = 0;
        while (at + NetBiosHeaderLength <= bytes.Length && bytes[at] == 0)
        {
            var length = (int)(BinaryPrimitives.ReadUInt32BigEndian(bytes.AsSpan(at)) & 0xFFFFFF);
            var start = at + NetBiosHeaderLength;
            ClearSmbSessionSetupResponses(bytes.AsSpan(start, Math.Min(length, bytes.Length - start)));
            at = start + length;
        }
    }

    private static void ClearSmbSessionSetupResponses(Span<byte> message)
    {
        if (IsNtlmV1SessionSetup(message))
        {
            message.Slice(SmbPasswordsOffset, 2 * NtlmV1ResponseLength).Clear();
        }
    }

    // Only two 24-byte passwords are replaced: any other lengths stay compared as the client sent them.
    private static bool IsNtlmV1SessionSetup(ReadOnlySpan<byte> message) =>
        message.Length >= SmbPasswordsOffset + (2 * NtlmV1ResponseLength)
        && message.StartsWith(SmbSessionSetupSignature)
        && message[SmbWordCountOffset] == SmbSessionSetupWordCount
        && BinaryPrimitives.ReadUInt16LittleEndian(message[SmbOemPasswordLengthOffset..]) == NtlmV1ResponseLength
        && BinaryPrimitives.ReadUInt16LittleEndian(message[SmbUnicodePasswordLengthOffset..]) == NtlmV1ResponseLength;

    private static void ClearNtlmRandomness(byte[] bytes)
    {
        var at = 0;
        int found;
        while ((found = bytes.AsSpan(at).IndexOf(NtlmAuthenticateSignature)) >= 0)
        {
            at += found;
            ClearNtlmAuthenticateMessage(bytes.AsSpan(at));
            at += NtlmAuthenticateSignature.Length;
        }
    }

    private static void ClearNtlmAuthenticateMessage(Span<byte> message)
    {
        if (message.Length < NtlmMicOffset)
        {
            return;
        }

        foreach (var field in NtlmRandomFields)
        {
            ClearSecurityBuffer(message, field);
        }

        if (FirstPayloadOffset(message) >= NtlmMicOffset + NtlmMicLength && message.Length >= NtlmMicOffset + NtlmMicLength)
        {
            message.Slice(NtlmMicOffset, NtlmMicLength).Clear();
        }
    }

    private static void ClearSecurityBuffer(Span<byte> message, int field)
    {
        var length = BinaryPrimitives.ReadUInt16LittleEndian(message[field..]);
        var offset = BinaryPrimitives.ReadUInt32LittleEndian(message[(field + 4)..]);
        if (offset + (long)length <= message.Length)
        {
            message.Slice((int)offset, length).Clear();
        }
    }

    // The MIC sits between the fixed fields and the payload only when the payload starts after it
    // (MS-NLMP 2.2.1.3), which a message with a Version field and a MIC shows by its offsets.
    private static long FirstPayloadOffset(ReadOnlySpan<byte> message)
    {
        var first = long.MaxValue;
        foreach (var field in NtlmSecurityBuffers)
        {
            if (BinaryPrimitives.ReadUInt16LittleEndian(message[field..]) > 0)
            {
                first = Math.Min(first, BinaryPrimitives.ReadUInt32LittleEndian(message[(field + 4)..]));
            }
        }

        return first;
    }
}
