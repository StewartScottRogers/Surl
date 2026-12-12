using System.Globalization;
using System.IO.Compression;
using Surl.Compression;

namespace Surl.Protocol.Http;

/// <summary>
/// The two content codings RFC 9842 defines and which of them a request's <c>Accept-Encoding</c> asks for (ADR-0214 decision 4):
/// <c>dcb</c> (section 4: <c>FF 44 43 42</c>, the dictionary's SHA-256, then a Brotli stream) and <c>dcz</c> (section 5: a
/// Zstandard skippable frame of those 32 bytes, then a Zstandard frame whose history is the dictionary as a raw prefix).
/// </summary>
internal static class CompressionDictionaryCoding
{
    /// <summary>The coding that uses the dictionary as the history of a Zstandard frame.</summary>
    public const string Zstandard = "dcz";

    /// <summary>The coding that writes a Brotli stream.</summary>
    public const string Brotli = "dcb";

    /// <summary>The largest file that is encoded: 4 MiB (ADR-0214 decision 10).</summary>
    public const long MaxFileBytes = 4L * 1024 * 1024;

    // RFC 9842 section 4: 0xff 0x44 0x43 0x42.
    private static readonly byte[] BrotliMagic = [0xFF, 0x44, 0x43, 0x42];

    // RFC 9842 section 5: a skippable frame (magic 0x184D2A5E, little-endian) of 32 bytes (0x00000020).
    private static readonly byte[] ZstandardMagic = [0x5E, 0x2A, 0x4D, 0x18, 0x20, 0x00, 0x00, 0x00];

    // Quality 1 is the encoder's one-pass fast path, which never refers to Brotli's built-in static dictionary. With a
    // compound dictionary RFC 9841 section 3.2 moves the static word ids, so a stream that referenced one would decode
    // wrongly for a client that holds the dictionary (ADR-0214 Amendment 2).
    private const int BrotliQuality = 1;
    private const int BrotliWindowBits = 22;

    /// <summary>
    /// The coding the request's <c>Accept-Encoding</c> fields ask for: the offered one of <c>dcz</c> and <c>dcb</c> with the
    /// higher quality value, <c>dcz</c> on a tie, and none when neither is offered with a quality above zero. A quality that
    /// is not a number from 0 to 1 withdraws the offer, and <c>*</c> offers neither (RFC 9842 asks for them by name).
    /// </summary>
    /// <param name="requestFields">The request's fields.</param>
    /// <returns><c>dcz</c>, <c>dcb</c> or <see langword="null"/>.</returns>
    public static string? Choose(IReadOnlyList<KeyValuePair<string, string>> requestFields)
    {
        var offers = requestFields
            .Where(field => field.Key.Equals("Accept-Encoding", StringComparison.OrdinalIgnoreCase))
            .SelectMany(field => field.Value.Split(','))
            .Select(ReadOffer)
            .ToArray();
        var zstandard = QualityOf(offers, Zstandard);
        var brotli = QualityOf(offers, Brotli);
        if (zstandard <= 0 && brotli <= 0)
        {
            return null;
        }

        return zstandard >= brotli ? Zstandard : Brotli;
    }

    /// <summary>The body of a <paramref name="coding"/> answer: the header, the dictionary's hash and the stream.</summary>
    /// <param name="coding"><see cref="Zstandard"/> or <see cref="Brotli"/>.</param>
    /// <param name="dictionary">The dictionary's bytes.</param>
    /// <param name="dictionaryHash">The 32-byte SHA-256 of <paramref name="dictionary"/>.</param>
    /// <param name="content">The file's bytes.</param>
    /// <returns>The encoded body.</returns>
    public static byte[] Encode(string coding, byte[] dictionary, byte[] dictionaryHash, byte[] content) =>
        coding == Zstandard
            ? [.. ZstandardMagic, .. dictionaryHash, .. ZstdFrameEncoder.Encode(content, dictionary)]
            : [.. BrotliMagic, .. dictionaryHash, .. BrotliStreamOf(content)];

    private static byte[] BrotliStreamOf(byte[] content)
    {
        var buffer = new byte[BrotliEncoder.GetMaxCompressedLength(content.Length)];
        BrotliEncoder.TryCompress(content, buffer, out var written, BrotliQuality, BrotliWindowBits);

        return buffer[..written];
    }

    private static (string Coding, double Quality) ReadOffer(string element)
    {
        var parts = element.Split(';');
        var coding = parts[0].Trim().ToLowerInvariant();
        var quality = 1.0;
        foreach (var parameter in parts.Skip(1).Select(part => part.Trim()))
        {
            if (parameter.StartsWith("q=", StringComparison.OrdinalIgnoreCase))
            {
                quality = double.TryParse(parameter[2..], NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var read) && read is >= 0 and <= 1 ? read : 0;
            }
        }

        return (coding, quality);
    }

    private static double QualityOf((string Coding, double Quality)[] offers, string coding) =>
        offers.Where(offer => offer.Coding == coding).Select(offer => offer.Quality).DefaultIfEmpty(0).Max();
}
