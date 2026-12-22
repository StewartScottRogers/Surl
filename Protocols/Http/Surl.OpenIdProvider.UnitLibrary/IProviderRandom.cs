namespace Surl.OpenIdProvider;

/// <summary>
/// The source of the provider's secrets: tokens, and later codes and keys (ADR-0211, decision 8).
/// It is not <c>IIdentifierRandom</c>, which ADR-0124 decision 6 keeps free of secrets.
/// </summary>
public interface IProviderRandom
{
    /// <summary>
    /// Draws bytes from the stream of one kind.
    /// </summary>
    /// <param name="kind">What the bytes are for.</param>
    /// <param name="count">How many bytes to draw.</param>
    /// <returns>The bytes.</returns>
    byte[] NextBytes(ProviderRandomKind kind, int count);
}
