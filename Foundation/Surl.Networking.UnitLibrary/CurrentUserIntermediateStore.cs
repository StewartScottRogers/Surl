using System.Runtime.Versioning;
using System.Security.Cryptography.X509Certificates;

namespace Surl.Networking;

/// <summary>
/// The current user's <c>CA</c> certificate store on Windows, guarded by a named mutex that every process of
/// that user shares, in every session.
/// </summary>
/// <param name="lockName">The mutex's name; <see cref="LockName"/> everywhere but in a test.</param>
/// <param name="lockWait">How long <see cref="TryLock"/> waits for another holder; <see cref="LockWait"/> everywhere but in a test.</param>
[SupportedOSPlatform("windows")]
internal sealed class CurrentUserIntermediateStore(string lockName, TimeSpan lockWait) : IUserIntermediateStore
{
    /// <summary>The name of the mutex that guards the store.</summary>
    public const string LockName = "Surl.ServedIntermediateCertificates";

    /// <summary>How long a start or a stop waits for another process's change before it leaves the store alone.</summary>
    public static readonly TimeSpan LockWait = TimeSpan.FromSeconds(30);

    /// <inheritdoc/>
    public IDisposable? TryLock()
    {
        Mutex? mutex = null;
        try
        {
            mutex = new Mutex(
                initiallyOwned: false, lockName, new NamedWaitHandleOptions { CurrentUserOnly = true, CurrentSessionOnly = false });
            if (mutex.WaitOne(lockWait))
            {
                return new HeldMutex(mutex);
            }
        }
        catch (AbandonedMutexException)
        {
            // Its holder was ended by force; the wait has given the mutex to this thread.
            return new HeldMutex(mutex!);
        }
        catch (Exception)
        {
            // Whatever the reason, a lock that cannot be had leaves the store alone and never stops a server.
        }

        mutex?.Dispose();
        return null;
    }

    /// <inheritdoc/>
    public IReadOnlyList<UserIntermediateEntry> ReadEntries()
    {
        using var store = Open(OpenFlags.ReadOnly);
        return [.. store.Certificates.Select(certificate => new UserIntermediateEntry(certificate.Thumbprint, certificate.FriendlyName))];
    }

    /// <inheritdoc/>
    public void Add(X509Certificate2 certificate, string friendlyName)
    {
        // A copy from the certificate's bytes carries neither a private key nor any property of the caller's.
        using var publicCopy = X509CertificateLoader.LoadCertificate(certificate.RawData);
        publicCopy.FriendlyName = friendlyName;
        using var store = Open(OpenFlags.ReadWrite);
        store.Add(publicCopy);
    }

    /// <inheritdoc/>
    public void Rename(string thumbprint, string friendlyName)
    {
        using var store = Open(OpenFlags.ReadWrite);
        UserIntermediateStores.ChangeEach(Find(store, thumbprint), certificate => certificate.FriendlyName = friendlyName);
    }

    /// <inheritdoc/>
    public void Remove(string thumbprint)
    {
        using var store = Open(OpenFlags.ReadWrite);
        UserIntermediateStores.ChangeEach(Find(store, thumbprint), store.Remove);
    }

    private static X509Certificate2Collection Find(X509Store store, string thumbprint) =>
        store.Certificates.Find(X509FindType.FindByThumbprint, thumbprint, validOnly: false);

    private static X509Store Open(OpenFlags flags)
    {
        var store = new X509Store(StoreName.CertificateAuthority, StoreLocation.CurrentUser);
        store.Open(flags | OpenFlags.OpenExistingOnly);
        return store;
    }

    private sealed class HeldMutex(Mutex mutex) : IDisposable
    {
        public void Dispose()
        {
            mutex.ReleaseMutex();
            mutex.Dispose();
        }
    }
}
