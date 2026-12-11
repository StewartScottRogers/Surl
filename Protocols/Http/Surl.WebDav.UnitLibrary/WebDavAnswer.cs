namespace Surl.WebDav;

/// <summary>
/// What the WebDAV library answers: the HTTP server maps it onto the wire of whichever HTTP version
/// carried the request (ADR-0213 decision 1).
/// </summary>
/// <param name="StatusCode">The status code.</param>
/// <param name="Fields">The response fields the library decides, in order; none for a plain error.</param>
/// <param name="Body">The body bytes; empty for a plain error, whose text the HTTP server writes.</param>
public sealed record WebDavAnswer(int StatusCode, IReadOnlyList<KeyValuePair<string, string>> Fields, byte[] Body);
