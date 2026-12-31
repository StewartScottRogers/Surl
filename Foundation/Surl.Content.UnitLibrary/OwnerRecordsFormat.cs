using System.Buffers.Binary;
using System.Text;

namespace Surl.Content;

/// <summary>
/// The bytes of <c>&lt;data directory&gt;/.surl/owners</c>, the file the content store keeps each
/// entry's owner and group in (ADR-0241 decision 2). Every integer is unsigned and big-endian.
/// </summary>
/// <remarks>
/// <see cref="Header"/>, the 14 ASCII bytes <c>SURL-OWNERS-1</c> and a line feed; the entry count
/// (4 bytes, at most <see cref="ContentStore.MaxOwnerRecords"/>); that many entries in strictly
/// ascending ordinal order of key. An entry is its key's UTF-8 length (4 bytes), the key's UTF-8
/// bytes (the request path that reaches the entry, starting with <c>/</c>, under
/// <c>/.surl/hidden-share-names</c> for one recorded under a hidden share's name), the owner ID
/// (4 bytes) and the group ID (4 bytes), not both zero. Then the end of the file.
/// </remarks>
internal static class OwnerRecordsFormat
{
    private static readonly UTF8Encoding StrictUtf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    private static ReadOnlySpan<byte> Header => "SURL-OWNERS-1\n"u8;

    /// <summary>The bytes of a file holding <paramref name="owners"/>.</summary>
    public static byte[] Encode(IReadOnlyDictionary<string, ContentStore.Ownership> owners)
    {
        var bytes = new MemoryStream();
        bytes.Write(Header);
        WriteUInt32(bytes, (uint)owners.Count);
        foreach ((string key, ContentStore.Ownership ownership) in owners.OrderBy(pair => pair.Key, StringComparer.Ordinal))
        {
            byte[] utf8 = Encoding.UTF8.GetBytes(key);
            WriteUInt32(bytes, (uint)utf8.Length);
            bytes.Write(utf8);
            WriteUInt32(bytes, ownership.OwnerId);
            WriteUInt32(bytes, ownership.GroupId);
        }

        return bytes.ToArray();
    }

    /// <summary>Decodes a file's bytes.</summary>
    /// <exception cref="InvalidDataException">The bytes are not an owner record file; the message is
    /// <see cref="ContentStore.MalformedOwnerRecordsReason"/>.</exception>
    public static Dictionary<string, ContentStore.Ownership> Decode(ReadOnlySpan<byte> bytes)
    {
        Require(bytes.StartsWith(Header));
        ReadOnlySpan<byte> rest = bytes[Header.Length..];
        uint count = ReadUInt32(ref rest);
        Require(count <= ContentStore.MaxOwnerRecords);
        var owners = new Dictionary<string, ContentStore.Ownership>(StringComparer.Ordinal);
        string previousKey = string.Empty;
        for (uint entry = 0; entry < count; entry++)
        {
            string key = ReadKey(ref rest);
            Require(key.StartsWith('/') && string.CompareOrdinal(previousKey, key) < 0);
            var ownership = new ContentStore.Ownership(ReadUInt32(ref rest), ReadUInt32(ref rest));
            Require(ownership != default);
            owners.Add(key, ownership);
            previousKey = key;
        }

        Require(rest.IsEmpty);
        return owners;
    }

    private static string ReadKey(ref ReadOnlySpan<byte> rest)
    {
        uint length = ReadUInt32(ref rest);
        Require(length <= (uint)rest.Length);
        ReadOnlySpan<byte> utf8 = rest[..(int)length];
        rest = rest[(int)length..];
        try
        {
            return StrictUtf8.GetString(utf8);
        }
        catch (DecoderFallbackException)
        {
            throw new InvalidDataException(ContentStore.MalformedOwnerRecordsReason);
        }
    }

    private static uint ReadUInt32(ref ReadOnlySpan<byte> rest)
    {
        Require(rest.Length >= sizeof(uint));
        uint value = BinaryPrimitives.ReadUInt32BigEndian(rest);
        rest = rest[sizeof(uint)..];
        return value;
    }

    private static void WriteUInt32(MemoryStream bytes, uint value)
    {
        Span<byte> encoded = stackalloc byte[sizeof(uint)];
        BinaryPrimitives.WriteUInt32BigEndian(encoded, value);
        bytes.Write(encoded);
    }

    private static void Require(bool condition)
    {
        if (!condition)
        {
            throw new InvalidDataException(ContentStore.MalformedOwnerRecordsReason);
        }
    }
}
