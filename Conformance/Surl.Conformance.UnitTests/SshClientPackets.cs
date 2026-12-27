using System.Buffers.Binary;

namespace Surl.Conformance;

/// <summary>
/// Reads what an SSH client sent in clear: its identification line and the binary packets before
/// its <c>SSH_MSG_NEWKEYS</c> (RFC 4253 sections 4.2, 6 and 7.3).
/// </summary>
internal static class SshClientPackets
{
    private const byte NewKeysMessageNumber = 21;

    /// <summary>
    /// Whether the client's bytes hold <c>SSH_MSG_NEWKEYS</c>, which a client sends only once it has
    /// accepted the key exchange.
    /// </summary>
    public static bool SentNewKeys(ReadOnlySpan<byte> clientBytes)
    {
        var lineEnd = clientBytes.IndexOf((byte)'\n');
        if (lineEnd < 0)
        {
            return false;
        }

        // Each packet: packet_length (4), padding_length (1), the message number, the rest.
        var rest = clientBytes[(lineEnd + 1)..];
        while (rest.Length >= 6)
        {
            var length = BinaryPrimitives.ReadUInt32BigEndian(rest);
            if (length < 2 || length > rest.Length - 4)
            {
                return false;
            }

            if (rest[5] == NewKeysMessageNumber)
            {
                return true;
            }

            rest = rest[(4 + (int)length)..];
        }

        return false;
    }
}
