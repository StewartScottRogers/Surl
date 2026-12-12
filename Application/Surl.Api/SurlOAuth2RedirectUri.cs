namespace Surl.Api;

/// <summary>
/// One redirect URI a client may use (<c>--oauth2-redirect-uri id=uri</c>, ADR-0211 decision 4), held in
/// <see cref="SurlServerOptions.OAuth2RedirectUris"/>.
/// </summary>
/// <param name="ClientId">The id of a client from <see cref="SurlServerOptions.OAuth2Clients"/> or <see cref="SurlServerOptions.OAuth2PublicClients"/>.</param>
/// <param name="Uri">The absolute URI: <c>https</c>, or <c>http</c> to a loopback address, with no fragment or wildcard.</param>
public sealed record SurlOAuth2RedirectUri(string ClientId, string Uri);
