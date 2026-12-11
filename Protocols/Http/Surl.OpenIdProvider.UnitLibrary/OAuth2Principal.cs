namespace Surl.OpenIdProvider;

/// <summary>
/// Who a live token stands for: the account a Bearer login made with it is judged as (ADR-0211, decision 2).
/// It never holds the token.
/// </summary>
/// <param name="Name">The principal's name: the client id for a client credentials token.</param>
/// <param name="ClientId">The client the token was issued to.</param>
/// <param name="Scope">The scope the token was granted, or <see langword="null"/>.</param>
public sealed record OAuth2Principal(string Name, string ClientId, string? Scope);
