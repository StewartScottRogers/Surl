namespace Surl.OpenIdProvider;

/// <summary>
/// A source that always draws the bytes 0, 1, 2 and so on, so a test knows the token it gets:
/// 32 of them are <c>AAECAwQFBgcICQoLDA0ODxAREhMUFRYXGBkaGxwdHh8</c> in base64url.
/// </summary>
internal sealed class FixedProviderRandom : IProviderRandom
{
    public const string FirstThirtyTwoBytesBase64Url = "AAECAwQFBgcICQoLDA0ODxAREhMUFRYXGBkaGxwdHh8";

    public byte[] NextBytes(ProviderRandomKind kind, int count) => [.. Enumerable.Range(0, count).Select(index => (byte)index)];
}
