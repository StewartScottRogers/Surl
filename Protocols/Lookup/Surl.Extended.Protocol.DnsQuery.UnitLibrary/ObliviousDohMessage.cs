using System.Buffers.Binary;

namespace Surl.Extended.Protocol.DnsQuery;

/// <summary>An <c>ObliviousDoHMessage</c> (RFC 9230 section 6.1): a message type, a key id and an encrypted message.</summary>
/// <param name="MessageType"><see cref="QueryType" /> or <see cref="ResponseType" /> (any other byte reads, so a caller can name it).</param>
/// <param name="KeyId">The target's key id in a query; the <c>resp_nonce</c> in a response.</param>
/// <param name="EncryptedMessage">The encrypted message, never empty.</param>
public sealed record ObliviousDohMessage(byte MessageType, byte[] KeyId, byte[] EncryptedMessage)
{
    /// <summary>The message type of a query.</summary>
    public const byte QueryType = 0x01;

    /// <summary>The message type of a response.</summary>
    public const byte ResponseType = 0x02;

    private const int MaxFieldSize = ushort.MaxValue;

    /// <summary>Reads one message; the bytes must be exactly the message.</summary>
    /// <param name="bytes">The message bytes.</param>
    /// <param name="message">Receives the message when the result is true.</param>
    /// <returns>True when the bytes are exactly one well-formed message.</returns>
    public static bool TryRead(ReadOnlySpan<byte> bytes, out ObliviousDohMessage message)
    {
        message = new ObliviousDohMessage(0, [], []);
        if (bytes.Length < 1 || !TryTakeField(bytes[1..], out byte[] keyId, out int keyIdEnd))
        {
            return false;
        }

        ReadOnlySpan<byte> rest = bytes[(1 + keyIdEnd)..];
        if (!TryTakeField(rest, out byte[] encrypted, out int encryptedEnd) || encryptedEnd != rest.Length || encrypted.Length == 0)
        {
            return false;
        }

        message = new ObliviousDohMessage(bytes[0], keyId, encrypted);
        return true;
    }

    /// <summary>Writes the message: the type, then each field with a two-byte length.</summary>
    /// <returns>The bytes.</returns>
    /// <exception cref="InvalidOperationException">A field is longer than 65 535 bytes, or the encrypted message is empty.</exception>
    public byte[] Write()
    {
        if (KeyId.Length > MaxFieldSize || EncryptedMessage.Length > MaxFieldSize || EncryptedMessage.Length == 0)
        {
            throw new InvalidOperationException("An Oblivious DoH message field is 1 to 65535 bytes (the key id 0 to 65535).");
        }

        return [MessageType, .. Length(KeyId.Length), .. KeyId, .. Length(EncryptedMessage.Length), .. EncryptedMessage];
    }

    private static bool TryTakeField(ReadOnlySpan<byte> bytes, out byte[] field, out int consumed)
    {
        field = [];
        consumed = 0;
        if (bytes.Length < 2)
        {
            return false;
        }

        int length = BinaryPrimitives.ReadUInt16BigEndian(bytes);
        if (bytes.Length < 2 + length)
        {
            return false;
        }

        field = bytes.Slice(2, length).ToArray();
        consumed = 2 + length;
        return true;
    }

    private static byte[] Length(int length) => [(byte)(length >> 8), (byte)length];
}
