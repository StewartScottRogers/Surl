namespace Surl.Protocol.Http;

/// <summary>
/// A request a scripted route answered, kept so a test can read back what it sent (ADR-0201).
/// </summary>
/// <param name="RouteId">The route that answered it.</param>
/// <param name="Method">The request method.</param>
/// <param name="Target">The request target as sent, query included.</param>
/// <param name="Headers">The request header fields, in order; the values of <c>Authorization</c> and <c>Proxy-Authorization</c> are replaced by <c>redacted</c>.</param>
/// <param name="Body">The request body, cut at <see cref="ScriptedHttpResponses.MaxRequestBodyBytes"/>.</param>
/// <param name="IsBodyTruncated">Whether the body was cut.</param>
public sealed record ScriptedHttpRequest(
    string RouteId,
    string Method,
    string Target,
    IReadOnlyList<KeyValuePair<string, string>> Headers,
    byte[] Body,
    bool IsBodyTruncated);
