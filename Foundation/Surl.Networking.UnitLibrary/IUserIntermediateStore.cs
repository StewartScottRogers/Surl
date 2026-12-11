using System.Security.Cryptography.X509Certificates;

namespace Surl.Networking;

/// <summary>
/// The user's store of intermediate certificate authorities, which on Windows
/// <see cref="System.Net.Security.SslStreamCertificateContext.Create(X509Certificate2, X509Certificate2Collection?, bool, System.Net.Security.SslCertificateTrust?)"/>
/// adds a served chain's intermediates to (ADR-0208).
/// </summary>
internal interface IUserIntermediateStore
{
    /// <summary>Whether the store holds <paramref name="certificate"/>, by thumbprint.</summary>
    /// <param name="certificate">The certificate to look for.</param>
    /// <returns><see langword="true"/> when it is there.</returns>
    bool Contains(X509Certificate2 certificate);

    /// <summary>Removes <paramref name="certificate"/>, by thumbprint; nothing when it is not there.</summary>
    /// <param name="certificate">The certificate to remove.</param>
    void Remove(X509Certificate2 certificate);
}
