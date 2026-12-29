using System.Runtime.Versioning;
using System.Security.Cryptography;

namespace Surl.Networking;

/// <summary>
/// The real store and its real lock, on Windows. Every certificate is this run's own; whether the store lets
/// one be removed depends on the machine (a hosted runner has denied it), so removals that are asserted are
/// asserted only where they were allowed.
/// </summary>
[TestClass]
[OSCondition(OperatingSystems.Windows)]
[SupportedOSPlatform("windows")]
public sealed class CurrentUserIntermediateStoreTests
{
    [TestMethod]
    public void AddRenameAndRemove_AFreshCertificate_AreSeenByTheNextRead()
    {
        using var chain = new TestChain();
        var store = CreateStore(UniqueLockName());
        var thumbprint = chain.Intermediate.Thumbprint;
        var longName = new string('n', 10_000);

        store.Add(chain.Intermediate, "first name");
        var added = FriendlyNameOf(store, thumbprint);
        store.Rename(thumbprint, longName);
        var renamed = FriendlyNameOf(store, thumbprint);

        Assert.AreEqual("first name", added);
        Assert.AreEqual(longName, renamed);
        try
        {
            store.Remove(thumbprint);
        }
        catch (CryptographicException)
        {
            Assert.Inconclusive("This machine's store refuses a removal.");
        }

        Assert.IsNull(FriendlyNameOf(store, thumbprint));
    }

    [TestMethod]
    public void TryLock_HeldByAnother_IsNullUntilItIsGivenBack()
    {
        var name = UniqueLockName();
        using var taken = new ManualResetEventSlim();
        using var giveBack = new ManualResetEventSlim();
        var holder = new Thread(() =>
        {
            using var held = CreateStore(name).TryLock();
            taken.Set();
            giveBack.Wait();
        });
        holder.Start();
        taken.Wait();

        var whileHeld = new CurrentUserIntermediateStore(name, TimeSpan.Zero).TryLock();
        giveBack.Set();
        holder.Join();
        using var afterwards = CreateStore(name).TryLock();

        Assert.IsNull(whileHeld);
        Assert.IsNotNull(afterwards);
    }

    [TestMethod]
    public void TryLock_ItsHolderEndedWithoutGivingItBack_IsTaken()
    {
        var name = UniqueLockName();
        using var mutex = new Mutex(
            initiallyOwned: false, name, new NamedWaitHandleOptions { CurrentUserOnly = true, CurrentSessionOnly = false });
        var holder = new Thread(() => mutex.WaitOne());
        holder.Start();
        holder.Join();

        using var held = CreateStore(name).TryLock();

        Assert.IsNotNull(held);
    }

    [TestMethod]
    public void TryLock_TheNameIsAnotherKindOfObject_IsNull()
    {
        var name = UniqueLockName();
        using var semaphore = new Semaphore(1, 1, name, new NamedWaitHandleOptions { CurrentUserOnly = true, CurrentSessionOnly = false });

        Assert.IsNull(CreateStore(name).TryLock());
    }

    private static string UniqueLockName() => $"surl test lock {Guid.NewGuid():N}";

    private static CurrentUserIntermediateStore CreateStore(string lockName) =>
        new(lockName, CurrentUserIntermediateStore.LockWait);

    private static string? FriendlyNameOf(CurrentUserIntermediateStore store, string thumbprint) =>
        store.ReadEntries().FirstOrDefault(entry => entry.Thumbprint == thumbprint)?.FriendlyName;
}
