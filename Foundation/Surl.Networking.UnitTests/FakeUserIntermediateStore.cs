using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace Surl.Networking;

/// <summary>A user's intermediate store in memory, which can refuse what a real one can refuse.</summary>
internal sealed class FakeUserIntermediateStore : IUserIntermediateStore
{
    /// <summary>Thumbprint to friendly name.</summary>
    public Dictionary<string, string> Held { get; } = [];

    public bool Lockable { get; set; } = true;

    public bool RefuseReading { get; set; }

    public bool RefuseChanges { get; set; }

    /// <summary>A thumbprint the store shows a second time, as the real one does for a certificate kept in two places.</summary>
    public string? ShownTwice { get; set; }

    public int LocksTaken { get; private set; }

    public int LocksHeld { get; private set; }

    public void HoldUnmarked(X509Certificate2 certificate, string friendlyName = "") => Held[certificate.Thumbprint] = friendlyName;

    public IDisposable? TryLock()
    {
        if (!Lockable)
        {
            return null;
        }

        LocksTaken++;
        LocksHeld++;
        return new Lease(this);
    }

    public IReadOnlyList<UserIntermediateEntry> ReadEntries()
    {
        Refuse(RefuseReading);
        var entries = Held.Select(held => new UserIntermediateEntry(held.Key, held.Value)).ToList();
        if (ShownTwice is not null)
        {
            entries.Add(new UserIntermediateEntry(ShownTwice, Held[ShownTwice]));
        }

        return entries;
    }

    public void Add(X509Certificate2 certificate, string friendlyName) => Set(certificate.Thumbprint, friendlyName);

    public void Rename(string thumbprint, string friendlyName) => Set(thumbprint, friendlyName);

    public void Remove(string thumbprint)
    {
        AssertLocked();
        Refuse(RefuseChanges);
        Held.Remove(thumbprint);
    }

    private void Set(string thumbprint, string friendlyName)
    {
        AssertLocked();
        Refuse(RefuseChanges);
        Held[thumbprint] = friendlyName;
    }

    private void AssertLocked() => Assert.AreEqual(1, LocksHeld, "The store is changed only under its lock.");

    private static void Refuse(bool refuse)
    {
        if (refuse)
        {
            throw new CryptographicException("Access is denied.");
        }
    }

    private sealed class Lease(FakeUserIntermediateStore store) : IDisposable
    {
        public void Dispose() => store.LocksHeld--;
    }
}
