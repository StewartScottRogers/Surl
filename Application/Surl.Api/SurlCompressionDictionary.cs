namespace Surl.Api;

/// <summary>
/// One compression dictionary of <see cref="SurlServerOptions.CompressionDictionaries"/> (<c>--compression-dictionary</c>, ADR-0214
/// decision 9): the file at <see cref="Path"/> of the served content is answered with <c>Use-As-Dictionary</c>, and a request that fits
/// <see cref="Match"/> and names its SHA-256 in <c>Available-Dictionary</c> is answered <c>dcz</c> or <c>dcb</c> (RFC 9842).
/// </summary>
/// <param name="Path">The dictionary's absolute path in the served content, such as <c>/dict.bin</c>; seed the file through <see cref="SurlServerOptions.Files"/> or a directory.</param>
/// <param name="Match">The URL Pattern pathname the dictionary serves, such as <c>/pages/*</c>; <see langword="null"/> is <c>surl</c>'s default, <c>/*</c>.</param>
/// <param name="MatchDestinations">The request destinations (<c>document</c>, <c>script</c> and the like) the dictionary serves; <see langword="null"/> or empty is every destination. May not hold null, an empty text or a comma.</param>
/// <param name="Id">The text <c>Use-As-Dictionary</c> carries as <c>id</c>; <see langword="null"/> carries none.</param>
public sealed record SurlCompressionDictionary(
    string Path,
    string? Match = null,
    IReadOnlyList<string>? MatchDestinations = null,
    string? Id = null);
