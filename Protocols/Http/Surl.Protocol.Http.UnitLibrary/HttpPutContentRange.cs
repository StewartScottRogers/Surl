using System.Globalization;
using Surl.HttpServing;

namespace Surl.Protocol.Http;

/// <summary>
/// The <c>Content-Range</c> of a <c>PUT</c> (RFC 9110 sections 14.4 and 14.5; ADR-0133,
/// amendment 3): the bytes of the stored file the body patches.
/// </summary>
/// <param name="First">The offset of the body's first byte, or -1 for a field that names no
/// range that could be applied.</param>
/// <param name="Last">The offset of the body's last byte.</param>
/// <param name="CompleteLength">The length of the whole file, or <see langword="null"/> when the
/// field gives it as <c>*</c>.</param>
internal sealed record HttpPutContentRange(long First, long Last, long? CompleteLength)
{
    private static readonly HttpPutContentRange Unreadable = new(-1, -1, null);

    /// <summary>
    /// The number of body bytes the range names.
    /// </summary>
    public long ByteCount => Last - First + 1;

    /// <summary>
    /// Whether the range ends where the whole file does, so nothing stored may follow it.
    /// </summary>
    public bool EndsTheFile => Last + 1 == CompleteLength;

    /// <summary>
    /// Whether the range can patch a file of <paramref name="storedLength"/> bytes: it was
    /// read, and leaves no gap after the bytes stored.
    /// </summary>
    /// <param name="storedLength">The stored file's length, 0 when there is none.</param>
    /// <returns><see langword="true"/> when the body may be written at <see cref="First"/>.</returns>
    public bool CanPatch(long storedLength) => First >= 0 && First <= storedLength;

    /// <summary>
    /// The request's <c>Content-Range</c>: <c>bytes first-last/length</c> or
    /// <c>bytes first-last/*</c>.
    /// </summary>
    /// <param name="request">The <c>PUT</c>.</param>
    /// <returns><see langword="null"/> when the request has no <c>Content-Range</c>; a range
    /// no file can be patched by when it has several, or one in any other form.</returns>
    public static HttpPutContentRange? Of(HttpRequest request)
    {
        var values = request.Fields
            .Where(field => field.Key.Equals("Content-Range", StringComparison.OrdinalIgnoreCase))
            .Select(field => field.Value)
            .ToArray();

        return values.Length == 0 ? null : Parse(values);
    }

    private static HttpPutContentRange Parse(string[] values)
    {
        const string unit = "bytes ";
        var value = values[0].Trim();
        if (values.Length > 1 || !value.StartsWith(unit, StringComparison.OrdinalIgnoreCase))
        {
            return Unreadable;
        }

        var parts = value[unit.Length..].Split('/');

        return parts.Length == 2 ? Parse(parts[0].Split('-'), parts[1]) : Unreadable;
    }

    private static HttpPutContentRange Parse(string[] positions, string length)
    {
        if (positions.Length != 2 || Number(positions[0]) is not { } first || Number(positions[1]) is not { } last || last < first)
        {
            return Unreadable;
        }

        if (length == "*")
        {
            return new HttpPutContentRange(first, last, null);
        }

        return Number(length) is { } complete && last < complete ? new HttpPutContentRange(first, last, complete) : Unreadable;
    }

    // Digits only, and short of long.MaxValue so that a range's byte count cannot overflow.
    private static long? Number(string digits) =>
        long.TryParse(digits, NumberStyles.None, CultureInfo.InvariantCulture, out var number) && number < long.MaxValue ? number : null;
}
