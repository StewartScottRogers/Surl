using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace Surl.Networking;

/// <summary>
/// Puts the intermediates <see cref="ServerTlsSettings"/> serve into the user's intermediate store and takes
/// them out again (ADR-0208), recording in each one's friendly name who serves it (ADR-0238): an entry is
/// removed only when Surl added it and no running owner is left, whether that is at the last dispose or, after a
/// process was ended by force, at the next start of a server with a chain. A certificate the store holds
/// without that record is the user's and is never touched. A host that starts many servers in one process, as
/// <c>Surl.Api</c> does, gives every start the same instance; it is injected, never static. Safe to share
/// between threads, and safe beside other processes.
/// </summary>
public sealed class IntermediateStoreLeases
{
    private readonly IUserIntermediateStore store;
    private readonly Lazy<ServedIntermediateOwner> self;
    private readonly Func<ServedIntermediateOwner, bool> isRunning;
    private readonly Lock gate = new();
    private readonly Dictionary<string, int> leaseCounts = [];

    /// <summary>Counts leases over the current user's <c>CA</c> store on Windows, and over nothing elsewhere.</summary>
    public IntermediateStoreLeases()
        : this(UserIntermediateStores.For(OperatingSystem.IsWindows()))
    {
    }

    internal IntermediateStoreLeases(IUserIntermediateStore store)
        : this(store, new Lazy<ServedIntermediateOwner>(ServedIntermediateOwner.ForThisProcess), ServedIntermediateOwner.IsRunning)
    {
    }

    internal IntermediateStoreLeases(
        IUserIntermediateStore store, Lazy<ServedIntermediateOwner> self, Func<ServedIntermediateOwner, bool> isRunning)
    {
        this.store = store;
        this.self = self;
        this.isRunning = isRunning;
    }

    /// <summary>
    /// Takes out what no running owner serves any more, then puts into the store each intermediate it lacks, and
    /// joins the owners of each one Surl added before; one it holds without Surl's record is left alone. A store
    /// that cannot be locked, read or written is left as it is, and nothing is thrown.
    /// </summary>
    /// <param name="intermediates">The intermediates about to be served; none leaves the store unread.</param>
    /// <returns>The ones leased, to hand back to <see cref="Release"/>.</returns>
    internal IReadOnlyList<X509Certificate2> Acquire(IReadOnlyList<X509Certificate2> intermediates)
    {
        List<X509Certificate2> leased = [];
        if (intermediates.Count == 0)
        {
            return leased;
        }

        var served = intermediates.DistinctBy(certificate => certificate.Thumbprint).ToList();
        lock (gate)
        {
            UnderStoreLock(friendlyNames =>
            {
                RemoveAbandoned(friendlyNames, [.. served.Select(certificate => certificate.Thumbprint)]);
                foreach (var intermediate in served)
                {
                    BestEffort(() => Lease(intermediate, friendlyNames, leased));
                }
            });
        }

        return leased;
    }

    /// <summary>
    /// Hands back leases from <see cref="Acquire"/>. The last one of a certificate leaves its owners, and removes
    /// it when no running owner is left. A store that refuses keeps the certificate, for a later start to take
    /// out; the lease is still released and nothing is thrown.
    /// </summary>
    /// <param name="leased">What <see cref="Acquire"/> returned.</param>
    internal void Release(IReadOnlyList<X509Certificate2> leased)
    {
        lock (gate)
        {
            var last = leased.Select(certificate => certificate.Thumbprint).Where(EndLease).ToList();
            if (last.Count == 0)
            {
                return;
            }

            UnderStoreLock(friendlyNames =>
            {
                foreach (var thumbprint in last)
                {
                    BestEffort(() => Leave(thumbprint, friendlyNames));
                }
            });
        }
    }

    // Keeping the store tidy is not serving: a store that refuses (a hosted Windows runner denies a removal,
    // BL-2802) must make neither starting nor stopping a server throw.
    private static void BestEffort(Action change)
    {
        try
        {
            change();
        }
        catch (CryptographicException)
        {
        }
    }

    private void UnderStoreLock(Action<Dictionary<string, string>> change) =>
        BestEffort(() =>
        {
            using var storeLock = store.TryLock();
            if (storeLock is not null)
            {
                // The store can show one certificate twice, once for each place it is kept in.
                change(store.ReadEntries()
                    .DistinctBy(entry => entry.Thumbprint)
                    .ToDictionary(entry => entry.Thumbprint, entry => entry.FriendlyName));
            }
        });

    private void RemoveAbandoned(Dictionary<string, string> friendlyNames, HashSet<string> served)
    {
        foreach (var (thumbprint, friendlyName) in friendlyNames)
        {
            if (!served.Contains(thumbprint)
                && ServedIntermediateMark.ReadOwners(friendlyName) is { } owners
                && !owners.Any(isRunning))
            {
                BestEffort(() => store.Remove(thumbprint));
            }
        }
    }

    private void Lease(X509Certificate2 intermediate, Dictionary<string, string> friendlyNames, List<X509Certificate2> leased)
    {
        var thumbprint = intermediate.Thumbprint;
        if (!friendlyNames.TryGetValue(thumbprint, out var friendlyName))
        {
            store.Add(intermediate, ServedIntermediateMark.Write([self.Value]));
        }
        else if (ServedIntermediateMark.ReadOwners(friendlyName) is { } owners)
        {
            store.Rename(thumbprint, ServedIntermediateMark.Write([.. OtherRunningOwners(owners), self.Value]));
        }
        else
        {
            return;
        }

        leaseCounts[thumbprint] = leaseCounts.GetValueOrDefault(thumbprint) + 1;
        leased.Add(intermediate);
    }

    // Whether this was the last lease of the certificate.
    private bool EndLease(string thumbprint)
    {
        var remaining = leaseCounts[thumbprint] - 1;
        if (remaining > 0)
        {
            leaseCounts[thumbprint] = remaining;
            return false;
        }

        leaseCounts.Remove(thumbprint);
        return true;
    }

    private void Leave(string thumbprint, Dictionary<string, string> friendlyNames)
    {
        // Gone, renamed by the user, or added again by someone else: no longer ours to remove.
        if (!friendlyNames.TryGetValue(thumbprint, out var friendlyName)
            || ServedIntermediateMark.ReadOwners(friendlyName) is not { } owners
            || !owners.Contains(self.Value))
        {
            return;
        }

        var others = OtherRunningOwners(owners);
        if (others.Count == 0)
        {
            store.Remove(thumbprint);
        }
        else
        {
            store.Rename(thumbprint, ServedIntermediateMark.Write(others));
        }
    }

    private List<ServedIntermediateOwner> OtherRunningOwners(IReadOnlyList<ServedIntermediateOwner> owners) =>
        [.. owners.Where(owner => owner != self.Value && isRunning(owner))];
}
