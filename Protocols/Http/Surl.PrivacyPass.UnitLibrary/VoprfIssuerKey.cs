using Surl.Cryptography.Voprf;

namespace Surl.PrivacyPass;

/// <summary>
/// The issuer's VOPRF key pair for token type 1. The secret key is held only here, reached only by the library's issuer and checker, and
/// never written anywhere (RFC 9578 section 5.5 asks that it is not reused in other protocols).
/// </summary>
public sealed class VoprfIssuerKey
{
    private VoprfIssuerKey(VoprfKeyPair pair)
    {
        SecretKey = pair.SecretKey;
        PublicKey = VoprfTokenKey.FromValidPublicKey(pair.PublicKey);
    }

    /// <summary>The public token key.</summary>
    public VoprfTokenKey PublicKey { get; }

    internal byte[] SecretKey { get; }

    /// <summary>Makes a key by RFC 9578 section 5.5's recommended method: <c>DeriveKeyPair(random(Ns), "PrivacyPass")</c>.</summary>
    /// <param name="random">Where the seed comes from; a seeded source gives the same key every time.</param>
    /// <returns>The key.</returns>
    public static VoprfIssuerKey Create(IPrivacyPassRandom random)
    {
        ArgumentNullException.ThrowIfNull(random);
        Span<byte> seed = stackalloc byte[VoprfP384Sha384.SeedLength];
        random.NextBytes(seed);

        return new VoprfIssuerKey(new VoprfP384Sha384(new VoprfRandomByteSource(random)).DeriveKeyPair(seed, VoprfTokenFormat.KeyDerivationInfo).Value!);
    }

    /// <summary>Makes a key from a secret key already held, as a key file gives it.</summary>
    /// <param name="secretKey">48 bytes, big-endian, in 1 to n-1.</param>
    /// <param name="key">The key, or null.</param>
    /// <returns>True when the secret key is a usable scalar.</returns>
    public static bool TryFromSecretKey(ReadOnlySpan<byte> secretKey, out VoprfIssuerKey? key)
    {
        var pair = VoprfP384Sha384.KeyPairFromSecretKey(secretKey);
        key = pair.IsSuccess ? new VoprfIssuerKey(pair.Value) : null;

        return key is not null;
    }
}
