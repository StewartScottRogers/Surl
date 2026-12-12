using Surl.HttpMessage;

namespace Surl.HttpServing;

/// <summary>
/// An interim (1xx) response written before an answer's final one, such as the draft upload
/// resumption protocol's <c>104 Upload Resumption Supported</c> (RFC 9110, section 15.2). It has a
/// status and fields and never a body; it does not end the exchange.
/// </summary>
/// <param name="Status">The interim status, 100 to 199 (never 101, which hands the connection over).</param>
/// <param name="Fields">The fields, in the order sent; HTTP/2 and HTTP/3 write the names lowercase.</param>
public sealed record HttpInterimResponse(HttpStatus Status, IReadOnlyList<KeyValuePair<string, string>> Fields);
