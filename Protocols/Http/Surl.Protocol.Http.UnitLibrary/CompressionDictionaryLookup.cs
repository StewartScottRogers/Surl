namespace Surl.Protocol.Http;

/// <summary>
/// What looking for the dictionary a request names found (ADR-0214 decision 3): nothing asked, a dictionary, or a reason none
/// is used. BL-2670's encoder reads <see cref="Dictionary"/> and <see cref="Hash"/>; the <c>Missed</c> event reads
/// <see cref="MissReason"/> and <see cref="DictionaryId"/>.
/// </summary>
/// <param name="Rule">The dictionary found; <see langword="null"/> when none was.</param>
/// <param name="Dictionary">The dictionary file's bytes as the store held them for this request; <see langword="null"/> when none was found.</param>
/// <param name="Hash">The SHA-256 of <paramref name="Dictionary"/>, which the request named; <see langword="null"/> when none was found.</param>
/// <param name="MissReason">
/// Why a well-formed <c>Available-Dictionary</c> found none: <c>hash-mismatch</c>, <c>not-matching</c>, <c>dictionary-missing</c>,
/// <c>too-large</c> or <c>cors</c>; <see langword="null"/> when one was found or the request asked for none.
/// </param>
/// <param name="DictionaryId">The <c>Dictionary-ID</c> the request sent, read and never checked; <see langword="null"/> when it sent none a String could be read from.</param>
public sealed record CompressionDictionaryLookup(
    CompressionDictionaryRule? Rule,
    byte[]? Dictionary,
    byte[]? Hash,
    string? MissReason,
    string? DictionaryId)
{
    /// <summary>The lookup of a request that names no usable dictionary: no field, a malformed one or a second one.</summary>
    public static CompressionDictionaryLookup NotAsked { get; } = new(null, null, null, null, null);

    /// <summary>Whether a dictionary was found.</summary>
    public bool IsFound => Rule is not null;
}
