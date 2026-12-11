using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace Surl.Networking;

/// <summary>
/// Counts how many <see cref="ServerTlsSettings"/> serve each intermediate certificate that creating the
/// certificate context put into the user's intermediate store, so the store entry is removed only when the
/// last of them is disposed (ADR-0208). A host that starts many servers in one process, as <c>Surl.Api</c>
/// does, gives every start the same instance; it is injected, never static. Safe to share between threads.
/// </summary>
public sealed class IntermediateStoreLeases
{
    private readonly IUserIntermediateStore store;
    private readonly Lock gate = new();
    private readonly Dictionary<string, int> leaseCounts = [];

    /// <summary>Counts leases over the current user's <c>CA</c> store on Windows, and over nothing elsewhere.</summary>
    public IntermediateStoreLeases()
        : this(UserIntermediateStores.For(OperatingSystem.IsWindows()))
    {
    }

    internal IntermediateStoreLeases(IUserIntermediateStore store) => this.store = store;

    /// <summary>
    /// Leases the intermediates the certificate context is about to add: one the leases already count joins its
    /// count; one the store does not hold is leased at one; one the store holds without a lease is the user's and
    /// is left alone.
    /// </summary>
    /// <param name="intermediates">The intermediates being served.</param>
    /// <returns>The ones leased, to hand back to <see cref="Release"/>.</returns>
    internal IReadOnlyList<X509Certificate2> Acquire(IReadOnlyList<X509Certificate2> intermediates)
    {
        lock (gate)
        {
            List<X509Certificate2> leased = [];
            foreach (var intermediate in intermediates.DistinctBy(certificate => certificate.Thumbprint))
            {
                if (leaseCounts.TryGetValue(intermediate.Thumbprint, out var count))
                {
                    leaseCounts[intermediate.Thumbprint] = count + 1;
                    leased.Add(intermediate);
                }
                else if (!store.Contains(intermediate))
                {
                    leaseCounts[intermediate.Thumbprint] = 1;
                    leased.Add(intermediate);
                }
            }

            return leased;
        }
    }

    /// <summary>Hands back leases from <see cref="Acquire"/>, removing from the store each intermediate whose last lease this is. A store that refuses a removal with a <see cref="CryptographicException"/> leaves the certificate behind; the lease is still released and nothing is thrown.</summary>
    /// <param name="leased">What <see cref="Acquire"/> returned.</param>
    internal void Release(IReadOnlyList<X509Certificate2> leased)
    {
        lock (gate)
        {
            foreach (var intermediate in leased)
            {
                var remaining = leaseCounts[intermediate.Thumbprint] - 1;
                if (remaining > 0)
                {
                    leaseCounts[intermediate.Thumbprint] = remaining;
                    continue;
                }

                leaseCounts.Remove(intermediate.Thumbprint);
                RemoveBestEffort(intermediate);
            }
        }
    }

    // Cleanup, not serving: a store that refuses the removal (a hosted Windows runner denies it) leaves
    // the certificate behind and must not make stopping a server throw (BL-2802).
    private void RemoveBestEffort(X509Certificate2 intermediate)
    {
        try
        {
            store.Remove(intermediate);
        }
        catch (CryptographicException)
        {
        }
    }
}
