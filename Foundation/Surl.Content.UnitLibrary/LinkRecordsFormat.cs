using System.Buffers.Binary;
using System.Text;

namespace Surl.Content;

/// <summary>
/// The bytes of <c>&lt;data directory&gt;/.surl/links</c>, the file the content store keeps the links
/// peers made in (ADR-0242 decision 9). Every integer is big-endian.
/// </summary>
/// <remarks>
/// <para>
/// <see cref="Header"/>, the 13 ASCII bytes <c>SURL-LINKS-1</c> and a line feed; the entry count
/// (4 bytes, unsigned, at most <see cref="ContentStore.MaxPeerLinks"/>); that many entries in
/// strictly ascending ordinal order of key. An entry is its key's UTF-8 length (4 bytes, unsigned)
/// and bytes, its target's UTF-8 length (4 bytes, unsigned) and bytes, and the time it was made as
/// .NET UTC ticks (8 bytes, signed, a time <see cref="DateTimeOffset"/> holds). Then the end of the
/// file.
/// </para>
/// <para>
/// The file is read as input no one vouches for. A key and a target are each a path as the store
/// writes one: <c>/</c>, or <c>/</c> and segments every request path may hold (so no <c>..</c>, no
/// <c>\</c>, no <c>:</c>, no empty segment), the first not <c>.surl</c>. A key may start with
/// <c>/.surl/hidden-share-names</c>, for a link recorded under a hidden share's name, is never
/// <c>/</c> itself, and a target is at most 4096 bytes. So no file makes a link that leaves the
/// served root.
/// </para>
/// </remarks>
internal static class LinkRecordsFormat
{
    private static readonly UTF8Encoding StrictUtf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    private static ReadOnlySpan<byte> Header => "SURL-LINKS-1\n"u8;

    private const string HiddenShareNamesPrefix = "/" + ContentStore.ServiceStateFolderName + "/" + ContentStore.HiddenShareNamesFolderName;

    /// <summary>
    /// The bytes of a file holding <paramref name="links"/>. A record <see cref="Decode"/> would
    /// refuse (one reached through a host link into a folder no request path can name) is left out,
    /// so the store never writes a file it cannot load.
    /// </summary>
    public static byte[] Encode(IReadOnlyDictionary<string, ContentStore.PeerLink> links)
    {
        KeyValuePair<string, ContentStore.PeerLink>[] kept =
        [
            .. links
                .Where(link => IsRecordedKey(link.Key) && IsRecordedTarget(link.Value.Target))
                .OrderBy(link => link.Key, StringComparer.Ordinal),
        ];
        var bytes = new MemoryStream();
        bytes.Write(Header);
        WriteUInt32(bytes, (uint)kept.Length);
        foreach ((string key, ContentStore.PeerLink link) in kept)
        {
            WriteText(bytes, key);
            WriteText(bytes, link.Target);
            WriteTime(bytes, link.MadeUtc);
        }

        return bytes.ToArray();
    }

    /// <summary>Decodes a file's bytes.</summary>
    /// <exception cref="InvalidDataException">The bytes are not a link record file; the message is
    /// <see cref="ContentStore.MalformedLinkRecordsReason"/>.</exception>
    public static Dictionary<string, ContentStore.PeerLink> Decode(ReadOnlySpan<byte> bytes)
    {
        Require(bytes.StartsWith(Header));
        ReadOnlySpan<byte> rest = bytes[Header.Length..];
        uint count = ReadUInt32(ref rest);
        Require(count <= ContentStore.MaxPeerLinks);
        var links = new Dictionary<string, ContentStore.PeerLink>(StringComparer.Ordinal);
        string previousKey = string.Empty;
        for (uint entry = 0; entry < count; entry++)
        {
            string key = ReadText(ref rest);
            Require(IsRecordedKey(key) && string.CompareOrdinal(previousKey, key) < 0);
            string target = ReadText(ref rest);
            Require(IsRecordedTarget(target));
            links.Add(key, new ContentStore.PeerLink(target, ReadTime(ref rest)));
            previousKey = key;
        }

        Require(rest.IsEmpty);
        return links;
    }

    private static bool IsRecordedKey(string key)
    {
        string path = key.StartsWith(HiddenShareNamesPrefix + "/", StringComparison.Ordinal)
            ? key[HiddenShareNamesPrefix.Length..]
            : key;
        return path != "/" && IsRequestPath(path);
    }

    private static bool IsRecordedTarget(string target) =>
        Encoding.UTF8.GetByteCount(target) <= ContentStore.MaxLinkTargetBytes && IsRequestPath(target);

    private static bool IsRequestPath(string path)
    {
        if (!path.StartsWith('/'))
        {
            return false;
        }

        string[] segments = path.Length == 1 ? [] : path[1..].Split('/');
        return Array.TrueForAll(segments, segment => segment.Length > 0 && RequestPathSegments.CheckSegment(segment) == ContentPathRefusal.None)
            && (segments.Length == 0 || !segments[0].Equals(ContentStore.ServiceStateFolderName, StringComparison.OrdinalIgnoreCase));
    }

    private static string ReadText(ref ReadOnlySpan<byte> rest)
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
            throw new InvalidDataException(ContentStore.MalformedLinkRecordsReason);
        }
    }

    private static DateTimeOffset ReadTime(ref ReadOnlySpan<byte> rest)
    {
        Require(rest.Length >= sizeof(long));
        long ticks = BinaryPrimitives.ReadInt64BigEndian(rest);
        rest = rest[sizeof(long)..];
        Require(ticks >= 0 && ticks <= DateTime.MaxValue.Ticks);
        return new DateTimeOffset(ticks, TimeSpan.Zero);
    }

    private static uint ReadUInt32(ref ReadOnlySpan<byte> rest)
    {
        Require(rest.Length >= sizeof(uint));
        uint value = BinaryPrimitives.ReadUInt32BigEndian(rest);
        rest = rest[sizeof(uint)..];
        return value;
    }

    private static void WriteText(MemoryStream bytes, string text)
    {
        byte[] utf8 = Encoding.UTF8.GetBytes(text);
        WriteUInt32(bytes, (uint)utf8.Length);
        bytes.Write(utf8);
    }

    private static void WriteTime(MemoryStream bytes, DateTimeOffset time)
    {
        Span<byte> encoded = stackalloc byte[sizeof(long)];
        BinaryPrimitives.WriteInt64BigEndian(encoded, time.UtcTicks);
        bytes.Write(encoded);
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
            throw new InvalidDataException(ContentStore.MalformedLinkRecordsReason);
        }
    }
}
