namespace Surl.OpenIdProvider;

/// <summary>
/// The refresh token book as it stood, for <see cref="OAuth2RefreshTokenBook.Restore"/>.
/// </summary>
/// <param name="IssuedCount">How many ids the book has numbered, so a restored book goes on from there.</param>
/// <param name="RefreshTokens">Every refresh token held, spent, revoked and expired ones included.</param>
public sealed record OAuth2RefreshTokenBookSnapshot(long IssuedCount, IReadOnlyList<OAuth2RefreshTokenRecord> RefreshTokens);
