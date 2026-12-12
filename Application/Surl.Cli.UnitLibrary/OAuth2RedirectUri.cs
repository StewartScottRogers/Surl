namespace Surl.Cli;

/// <summary>
/// One <c>--oauth2-redirect-uri</c> (ADR-0211 decision 4): a redirect URI registered for one client, compared exactly when
/// the client asks for a code (RFC 6749 section 3.1.2.3).
/// </summary>
/// <param name="ClientId">The id of the client, an <c>--oauth2-client</c> or <c>--oauth2-public-client</c>.</param>
/// <param name="Uri">The absolute redirect URI as written: <c>https</c>, or <c>http</c> to a loopback address.</param>
public sealed record OAuth2RedirectUri(string ClientId, string Uri);
