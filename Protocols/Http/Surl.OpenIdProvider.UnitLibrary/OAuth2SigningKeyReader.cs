using System.Security.Cryptography;
using Surl.Jose;

namespace Surl.OpenIdProvider;

/// <summary>
/// Reads the PEM of <c>--oauth2-signing-key</c> (ADR-0211 decision 4): a <c>PRIVATE KEY</c> (PKCS#8), <c>RSA PRIVATE KEY</c>
/// or <c>EC PRIVATE KEY</c> block holding an RSA key of 2048 bits or more, or an EC P-256 key. Every other text is a
/// problem, and no problem text holds key material.
/// </summary>
public static class OAuth2SigningKeyReader
{
    /// <summary>The fewest bits an RSA signing key may have.</summary>
    public const int MinimumRsaKeyBits = 2048;

    /// <summary>The problem text for a file that holds no private key this provider can sign with.</summary>
    public const string NotASupportedPrivateKey = "not a PKCS#8, RSA or EC private key";

    /// <summary>The problem text for an RSA key under <see cref="MinimumRsaKeyBits"/> bits.</summary>
    public const string WeakRsaKey = "an RSA key needs 2048 bits or more";

    /// <summary>The problem text for an EC key on a curve other than P-256.</summary>
    public const string UnsupportedCurve = "an EC key must be on curve P-256";

    private const string P256Oid = "1.2.840.10045.3.1.7";

    /// <summary>Reads a PEM into a signing key.</summary>
    /// <param name="pem">The PEM text.</param>
    /// <param name="problem">Why the text is no usable key; <see langword="null"/> when it is one.</param>
    /// <returns>The key, or <see langword="null"/> with <paramref name="problem"/> set.</returns>
    public static OAuth2SigningKey? TryRead(string pem, out string? problem)
    {
        ArgumentNullException.ThrowIfNull(pem);

        var rsa = TryImportRsa(pem);
        if (rsa is not null)
        {
            problem = rsa.KeySize < MinimumRsaKeyBits ? WeakRsaKey : null;

            return problem is null ? new OAuth2SigningKey(JwsAlgorithm.Rs256, rsa) : Discard(rsa);
        }

        var ecdsa = TryImportEcdsa(pem);
        if (ecdsa is null)
        {
            problem = NotASupportedPrivateKey;

            return null;
        }

        problem = ecdsa.ExportParameters(false).Curve.Oid.Value == P256Oid ? null : UnsupportedCurve;

        return problem is null ? new OAuth2SigningKey(JwsAlgorithm.Es256, ecdsa) : Discard(ecdsa);
    }

    private static OAuth2SigningKey? Discard(IDisposable key)
    {
        key.Dispose();

        return null;
    }

    private static RSA? TryImportRsa(string pem)
    {
        var key = RSA.Create();
        try
        {
            key.ImportFromPem(pem);
            _ = key.ExportParameters(true);

            return key;
        }
        catch (Exception exception) when (exception is ArgumentException or CryptographicException)
        {
            key.Dispose();

            return null;
        }
    }

    private static ECDsa? TryImportEcdsa(string pem)
    {
        var key = ECDsa.Create();
        try
        {
            key.ImportFromPem(pem);
            _ = key.ExportParameters(true);

            return key;
        }
        catch (Exception exception) when (exception is ArgumentException or CryptographicException)
        {
            key.Dispose();

            return null;
        }
    }
}
