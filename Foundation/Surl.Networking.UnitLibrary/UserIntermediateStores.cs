using System.Security.Cryptography.X509Certificates;

namespace Surl.Networking;

/// <summary>
/// Keeps a served chain's intermediates out of the user's certificate store once serving has ended
/// (ADR-0208): on Windows <c>SslStreamCertificateContext.Create</c> adds them to
/// <c>Cert:\CurrentUser\CA</c> and never removes them, and Schannel needs them there while the
/// context serves, so they are removed when the settings are disposed, and only those the store did
/// not hold before.
/// </summary>
internal static class UserIntermediateStores
{
    /// <summary>
    /// The store for the platform: the current user's <c>CA</c> store on Windows, where the context
    /// writes to it; none to touch anywhere else.
    /// </summary>
    /// <param name="isWindows">Whether the process runs on Windows.</param>
    /// <returns>The store the intermediates are checked against and removed from.</returns>
    public static IUserIntermediateStore For(bool isWindows) =>
        isWindows ? new CurrentUserIntermediateStore() : new NoIntermediateStore();

    /// <summary>
    /// Passes every certificate the store holds to the removal, in order; a refusal is the caller's to see.
    /// Apart from the store, so it is tested without a machine that allows a removal from one.
    /// </summary>
    /// <param name="held">The store's entries for one intermediate; possibly none.</param>
    /// <param name="remove">What removes one entry from the store.</param>
    internal static void RemoveEach(X509Certificate2Collection held, Action<X509Certificate2> remove)
    {
        foreach (var certificate in held)
        {
            remove(certificate);
        }
    }

    private sealed class NoIntermediateStore : IUserIntermediateStore
    {
        public bool Contains(X509Certificate2 certificate) => true;

        public void Remove(X509Certificate2 certificate)
        {
        }
    }

    private sealed class CurrentUserIntermediateStore : IUserIntermediateStore
    {
        public bool Contains(X509Certificate2 certificate)
        {
            using var store = Open(OpenFlags.ReadOnly | OpenFlags.OpenExistingOnly);
            return store.Certificates.Find(X509FindType.FindByThumbprint, certificate.Thumbprint, validOnly: false).Count > 0;
        }

        public void Remove(X509Certificate2 certificate)
        {
            using var store = Open(OpenFlags.ReadWrite | OpenFlags.OpenExistingOnly);
            RemoveEach(store.Certificates.Find(X509FindType.FindByThumbprint, certificate.Thumbprint, validOnly: false), store.Remove);
        }

        private static X509Store Open(OpenFlags flags)
        {
            var store = new X509Store(StoreName.CertificateAuthority, StoreLocation.CurrentUser);
            store.Open(flags);
            return store;
        }
    }
}
