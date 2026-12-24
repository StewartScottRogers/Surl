namespace Surl.OpenIdProvider;

/// <summary>
/// One change to the client book or the token book, as the book tells whoever watches it. The name says what changed and
/// never carries a secret or a token value: <c>client/&lt;id&gt;</c> for a client and <c>client/&lt;id&gt;/token/&lt;token id&gt;</c>
/// for a token (ADR-0211, decision 6, part 2).
/// </summary>
/// <param name="Kind">Whether the thing was written or deleted.</param>
/// <param name="Name">The client, or the client and the token id.</param>
/// <param name="ExchangeId">The exchange of the request that made the change; <see langword="null"/> for one no request made, such as a
/// seed or a test's operation.</param>
public sealed record OAuth2BookChange(OAuth2BookChangeKind Kind, string Name, long? ExchangeId = null);
