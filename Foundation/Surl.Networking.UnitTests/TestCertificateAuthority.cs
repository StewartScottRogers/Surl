using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace Surl.Networking;

/// <summary>
/// A certificate authority made at test time: its certificate, and the key it signs other test certificates with.
/// The key is never attached to the certificate, so on macOS making an authority and signing with it is no keychain
/// work (BL-3039). Disposing it disposes both.
/// </summary>
internal sealed class TestCertificateAuthority(X509Certificate2 certificate, ECDsa key) : IDisposable
{
    /// <summary>The authority's certificate, without a private key.</summary>
    public X509Certificate2 Certificate => certificate;

    /// <summary>Signs with the authority's key.</summary>
    public X509SignatureGenerator SignatureGenerator => X509SignatureGenerator.CreateForECDsa(key);

    public void Dispose()
    {
        certificate.Dispose();
        key.Dispose();
    }
}
