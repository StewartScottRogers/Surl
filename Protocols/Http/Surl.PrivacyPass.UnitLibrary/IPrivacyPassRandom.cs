namespace Surl.PrivacyPass;

/// <summary>The randomness of Privacy Pass keys, nonces and blinding. Never <c>IIdentifierRandom</c> (ADR-0124 decision 6).</summary>
public interface IPrivacyPassRandom
{
    /// <summary>Fills <paramref name="destination" /> with the next bytes.</summary>
    /// <param name="destination">The bytes to fill.</param>
    void NextBytes(Span<byte> destination);
}
