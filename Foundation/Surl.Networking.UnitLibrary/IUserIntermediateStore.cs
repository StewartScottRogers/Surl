using System.Security.Cryptography.X509Certificates;

namespace Surl.Networking;

/// <summary>
/// The user's store of intermediate certificate authorities, where on Windows a served chain's
/// intermediates have to be while they are served (ADR-0208), and where the friendly name of each
/// one Surl added records who serves it (ADR-0238). Every member may throw
/// <see cref="System.Security.Cryptography.CryptographicException"/> when the store refuses.
/// </summary>
internal interface IUserIntermediateStore
{
    /// <summary>
    /// Takes the lock that every Surl process of this user holds while it reads and changes the store,
    /// so that no process acts on what another is about to change.
    /// </summary>
    /// <returns>Disposed, on the same thread, to give the lock back; <see langword="null"/> when the store is not to be touched.</returns>
    IDisposable? TryLock();

    /// <summary>Every certificate the store holds.</summary>
    /// <returns>Each one's thumbprint and friendly name.</returns>
    IReadOnlyList<UserIntermediateEntry> ReadEntries();

    /// <summary>Adds <paramref name="certificate"/>, without any private key, under <paramref name="friendlyName"/>.</summary>
    /// <param name="certificate">The certificate to add.</param>
    /// <param name="friendlyName">The friendly name it is stored with.</param>
    void Add(X509Certificate2 certificate, string friendlyName);

    /// <summary>Changes the friendly name of the certificate with <paramref name="thumbprint"/>; nothing when it is not there.</summary>
    /// <param name="thumbprint">The certificate's thumbprint.</param>
    /// <param name="friendlyName">The friendly name it gets.</param>
    void Rename(string thumbprint, string friendlyName);

    /// <summary>Removes the certificate with <paramref name="thumbprint"/>; nothing when it is not there.</summary>
    /// <param name="thumbprint">The certificate's thumbprint.</param>
    void Remove(string thumbprint);
}
