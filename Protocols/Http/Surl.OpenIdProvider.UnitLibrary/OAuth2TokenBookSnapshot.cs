namespace Surl.OpenIdProvider;

/// <summary>
/// The token book as it stood, for <see cref="OAuth2TokenBook.Restore"/>.
/// </summary>
/// <param name="IssuedCount">How many ids the book has numbered, so a restored book goes on from there.</param>
/// <param name="Tokens">Every token held, expired and revoked ones included.</param>
public sealed record OAuth2TokenBookSnapshot(long IssuedCount, IReadOnlyList<OAuth2TokenRecord> Tokens);
