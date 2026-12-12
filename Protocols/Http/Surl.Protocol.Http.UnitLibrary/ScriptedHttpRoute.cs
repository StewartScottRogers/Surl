namespace Surl.Protocol.Http;

/// <summary>
/// One scripted HTTP answer (ADR-0201): the request it matches and the response it gives. A test adds it through the
/// <c>routes</c> store's <c>add_route</c> operation.
/// </summary>
/// <param name="Id">The route's identifier, <c>r1</c>, <c>r2</c> and so on in the order routes were added.</param>
/// <param name="Method">The request method it matches, upper case, or <c>*</c> for every method; a <c>GET</c> route also answers <c>HEAD</c>.</param>
/// <param name="PathPattern">The request path (without its query) it matches: literal text in which each <c>*</c> matches any run of characters.</param>
/// <param name="Status">The response status, 200 to 599.</param>
/// <param name="Body">The response body, UTF-8; empty for none.</param>
/// <param name="ContentType">The <c>Content-Type</c> of a non-empty body; null for <c>text/plain; charset=utf-8</c>.</param>
/// <param name="Headers">Further response header fields, in order.</param>
/// <param name="Times">How many requests it answers before it stops matching; null for every request.</param>
/// <param name="KeepOnReset">Whether a reset keeps it (with its count restored).</param>
/// <param name="InterimResponses">The interim (1xx) responses sent, in order, before each final answer; null for none (ADR-0201 amendment, BL-2825).</param>
public sealed record ScriptedHttpRoute(
    string Id,
    string Method,
    string PathPattern,
    int Status,
    byte[] Body,
    string? ContentType,
    IReadOnlyList<KeyValuePair<string, string>> Headers,
    int? Times,
    bool KeepOnReset,
    IReadOnlyList<Surl.HttpServing.HttpInterimResponse>? InterimResponses = null);
