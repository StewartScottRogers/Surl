namespace Surl.OpenIdProvider;

/// <summary>
/// An authorization code as it was issued, the only moment its value is known to the book.
/// </summary>
/// <param name="Id">The code's id in the book, safe to publish.</param>
/// <param name="Value">The code's value, which the book keeps only as a SHA-256.</param>
public sealed record OAuth2IssuedCode(string Id, string Value);
