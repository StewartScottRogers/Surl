namespace Surl.OpenIdProvider;

/// <summary>
/// The code book as it stood, for <see cref="OAuth2CodeBook.Restore"/>.
/// </summary>
/// <param name="IssuedCount">How many ids the book has numbered, so a restored book goes on from there.</param>
/// <param name="Codes">Every code held, used and expired ones included.</param>
public sealed record OAuth2CodeBookSnapshot(long IssuedCount, IReadOnlyList<OAuth2CodeRecord> Codes);
