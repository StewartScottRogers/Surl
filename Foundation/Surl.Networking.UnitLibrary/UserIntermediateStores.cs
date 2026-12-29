using System.Security.Cryptography.X509Certificates;

namespace Surl.Networking;

/// <summary>
/// The user's intermediate store by platform: on Windows <c>SslStreamCertificateContext.Create</c> adds a
/// served chain's intermediates to <c>Cert:\CurrentUser\CA</c>, and Schannel needs them there while the
/// context serves (ADR-0208); elsewhere there is no store to touch.
/// </summary>
internal static class UserIntermediateStores
{
    /// <summary>
    /// The store for the platform: the current user's <c>CA</c> store on Windows; none to touch anywhere else.
    /// </summary>
    /// <param name="isWindows">Whether the process runs on Windows.</param>
    /// <returns>The store <see cref="IntermediateStoreLeases"/> adds to and removes from.</returns>
    public static IUserIntermediateStore For(bool isWindows) =>
#pragma warning disable CA1416 // isWindows is OperatingSystem.IsWindows() everywhere but in a test of the other answer.
        isWindows
            ? new CurrentUserIntermediateStore(CurrentUserIntermediateStore.LockName, CurrentUserIntermediateStore.LockWait)
            : new NoIntermediateStore();
#pragma warning restore CA1416

    /// <summary>
    /// Passes every certificate the store found to the change, in order; a refusal is the caller's to see.
    /// Apart from the store, so it is tested without a machine that allows a removal from one.
    /// </summary>
    /// <param name="held">The store's entries for one certificate; possibly none.</param>
    /// <param name="change">What removes or renames one entry.</param>
    internal static void ChangeEach(X509Certificate2Collection held, Action<X509Certificate2> change)
    {
        foreach (var certificate in held)
        {
            change(certificate);
        }
    }

    private sealed class NoIntermediateStore : IUserIntermediateStore
    {
        public IDisposable? TryLock() => null;

        public IReadOnlyList<UserIntermediateEntry> ReadEntries() => [];

        public void Add(X509Certificate2 certificate, string friendlyName)
        {
        }

        public void Rename(string thumbprint, string friendlyName)
        {
        }

        public void Remove(string thumbprint)
        {
        }
    }
}
