namespace Surl.Protocol.Http;

/// <summary>
/// One answer the compression dictionaries took part in (ADR-0214 decision 8): a <c>Used</c> answer made with a dictionary, or a
/// <c>Missed</c> one that named a dictionary and got none. It holds paths, a coding, a reason and byte counts, never a byte of a
/// dictionary or a page.
/// </summary>
/// <param name="Path">The request path of the page, without its query.</param>
/// <param name="DictionaryPath">The dictionary's path; <see langword="null"/> for a miss.</param>
/// <param name="Coding">The coding chosen, <c>dcz</c> or <c>dcb</c>.</param>
/// <param name="Reason">Why no dictionary was used (<c>hash-mismatch</c>, <c>not-matching</c>, <c>dictionary-missing</c>, <c>too-large</c>, <c>cors</c>); <see langword="null"/> for a use.</param>
/// <param name="DictionaryId">The <c>Dictionary-ID</c> as the request sent it; <see langword="null"/> when it sent none.</param>
/// <param name="OriginalBytes">The page's bytes before coding; 0 for a miss.</param>
/// <param name="EncodedBytes">The encoded body's bytes; 0 for a miss.</param>
/// <param name="ExchangeId">The exchange of the request answered; <see langword="null"/> when none was given.</param>
public sealed record CompressionDictionaryUse(
    string Path,
    string? DictionaryPath,
    string Coding,
    string? Reason,
    string? DictionaryId,
    long OriginalBytes,
    long EncodedBytes,
    long? ExchangeId = null)
{
    /// <summary>Whether a dictionary was used.</summary>
    public bool WasUsed => Reason is null;
}
