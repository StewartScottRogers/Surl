using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace Surl.Networking;

[TestClass]
public sealed class IntermediateStoreLeasesTests
{
    private static readonly FixedTimeProvider Time = new(TestCertificates.Now);

    // Public certificates only: what the store is asked about is a thumbprint.
    private static readonly Lazy<TestCertificateAuthority> Root = new(() => TestCertificates.CreateCertificateAuthority("CN=surl leases root"));

    private static readonly Lazy<TestCertificateAuthority> First = new(
        () => TestCertificates.CreateIntermediateAuthority(Root.Value, "CN=surl leases first"));

    private static readonly Lazy<TestCertificateAuthority> Second = new(
        () => TestCertificates.CreateIntermediateAuthority(Root.Value, "CN=surl leases second"));

    private readonly FakeUserIntermediateStore store = new();
    private readonly HashSet<ServedIntermediateOwner> endedOwners = [];

    private static X509Certificate2 FirstCertificate => First.Value.Certificate;

    private static X509Certificate2 SecondCertificate => Second.Value.Certificate;

    [TestMethod]
    public void Acquire_AnIntermediateTheStoreLacks_IsAddedUnderThisOwnerAndRemovedByTheLastRelease()
    {
        var leases = CreateLeases(1);

        var leased = leases.Acquire([FirstCertificate, FirstCertificate]);
        var owners = OwnersOf(FirstCertificate);
        leases.Release(leased);

        CollectionAssert.AreEqual(new[] { Owner(1) }, owners);
        Assert.IsEmpty(store.Held);
    }

    [TestMethod]
    public void Acquire_NoIntermediates_LeavesTheStoreUnread()
    {
        var leases = CreateLeases(1);

        leases.Release(leases.Acquire([]));

        Assert.AreEqual(0, store.LocksTaken);
    }

    [TestMethod]
    [DataRow("", DisplayName = "no friendly name")]
    [DataRow("Contoso intermediate", DisplayName = "the user's friendly name")]
    public void Acquire_ACertificateTheUserAlreadyHad_IsNeitherRenamedNorRemoved(string friendlyName)
    {
        store.HoldUnmarked(FirstCertificate, friendlyName);
        var leases = CreateLeases(1);

        var leased = leases.Acquire([FirstCertificate]);
        leases.Release(leased);

        Assert.IsEmpty(leased);
        Assert.AreEqual(friendlyName, store.Held[FirstCertificate.Thumbprint]);
    }

    [TestMethod]
    public void Release_ACertificateTheUserAddedOverSurlsEntry_Stays()
    {
        var leases = CreateLeases(1);
        var leased = leases.Acquire([FirstCertificate]);
        store.HoldUnmarked(FirstCertificate, "Contoso intermediate");

        leases.Release(leased);

        Assert.AreEqual("Contoso intermediate", store.Held[FirstCertificate.Thumbprint]);
    }

    [TestMethod]
    public void Release_AnEntryAnotherOwnerAddedAfreshWhileThisOneServed_Stays()
    {
        var leases = CreateLeases(1);
        var leased = leases.Acquire([FirstCertificate]);
        store.Held[FirstCertificate.Thumbprint] = ServedIntermediateMark.Write([Owner(2)]);

        leases.Release(leased);

        CollectionAssert.AreEqual(new[] { Owner(2) }, OwnersOf(FirstCertificate));
    }

    [TestMethod]
    public void Release_AnEntryThatIsAlreadyGone_ChangesNothing()
    {
        var leases = CreateLeases(1);
        var leased = leases.Acquire([FirstCertificate]);
        store.Held.Clear();

        leases.Release(leased);

        Assert.IsEmpty(store.Held);
    }

    [TestMethod]
    public void Release_TwoLeasesOfOneInstance_RemoveOnlyWithTheLast()
    {
        var leases = CreateLeases(1);
        var first = leases.Acquire([FirstCertificate]);
        var second = leases.Acquire([FirstCertificate]);

        leases.Release(first);
        var heldAfterTheFirst = store.Held.Count;
        leases.Release(second);

        Assert.AreEqual(1, heldAfterTheFirst);
        Assert.IsEmpty(store.Held);
    }

    [TestMethod]
    public void Release_TwoProcessesServingOneChain_TakesItFromNeitherWhileItServes()
    {
        var one = CreateLeases(1);
        var other = CreateLeases(2);
        var leasedByOne = one.Acquire([FirstCertificate]);
        var leasedByOther = other.Acquire([FirstCertificate]);

        one.Release(leasedByOne);
        var ownersAfterTheFirstStopped = OwnersOf(FirstCertificate);
        other.Release(leasedByOther);

        CollectionAssert.AreEqual(new[] { Owner(2) }, ownersAfterTheFirstStopped);
        Assert.IsEmpty(store.Held);
    }

    [TestMethod]
    public void Release_TheOtherOwnerWasEndedByForce_RemovesTheCertificate()
    {
        var ended = CreateLeases(1);
        var last = CreateLeases(2);
        _ = ended.Acquire([FirstCertificate]);
        var leased = last.Acquire([FirstCertificate]);
        endedOwners.Add(Owner(1));

        last.Release(leased);

        Assert.IsEmpty(store.Held);
    }

    [TestMethod]
    public void Acquire_AnotherChain_TakesOutWhatOnlyEndedOwnersServedAndNothingElse()
    {
        using var served = TestCertificates.CreateIntermediateAuthority(Root.Value, "CN=surl leases served");
        using var users = TestCertificates.CreateIntermediateAuthority(Root.Value, "CN=surl leases users");
        store.Held["abandoned"] = ServedIntermediateMark.Write([Owner(1), Owner(2)]);
        store.Held["half-abandoned"] = ServedIntermediateMark.Write([Owner(1), Owner(3)]);
        store.HoldUnmarked(users.Certificate);
        store.Held["strange"] = "Surl served intermediate, in use by someone";
        endedOwners.Add(Owner(1));
        endedOwners.Add(Owner(2));

        _ = CreateLeases(4).Acquire([served.Certificate]);

        CollectionAssert.AreEquivalent(
            new[] { "half-abandoned", "strange", users.Certificate.Thumbprint, served.Certificate.Thumbprint },
            store.Held.Keys.ToArray());
    }

    [TestMethod]
    public void Acquire_TheSameChainAfterAForcedEnd_TakesItOverAndRemovesItAtTheEnd()
    {
        _ = CreateLeases(1).Acquire([FirstCertificate]);
        endedOwners.Add(Owner(1));
        var leases = CreateLeases(2);

        var leased = leases.Acquire([FirstCertificate]);
        var owners = OwnersOf(FirstCertificate);
        leases.Release(leased);

        CollectionAssert.AreEqual(new[] { Owner(2) }, owners);
        Assert.IsEmpty(store.Held);
    }

    [TestMethod]
    public void Acquire_ACertificateTheStoreShowsTwice_IsLeasedOnce()
    {
        store.HoldUnmarked(FirstCertificate);
        store.ShownTwice = FirstCertificate.Thumbprint;

        var leased = CreateLeases(1).Acquire([FirstCertificate, SecondCertificate]);

        Assert.AreSame(SecondCertificate, leased.Single());
    }

    [TestMethod]
    public void Acquire_TheStoreCannotBeLocked_LeavesItAloneAndLeasesNothing()
    {
        store.Lockable = false;
        store.Held["abandoned"] = ServedIntermediateMark.Write([Owner(1)]);
        endedOwners.Add(Owner(1));

        var leased = CreateLeases(2).Acquire([FirstCertificate]);

        Assert.IsEmpty(leased);
        CollectionAssert.AreEqual(new[] { "abandoned" }, store.Held.Keys.ToArray());
    }

    [TestMethod]
    public void Release_TheStoreCannotBeLocked_LeavesTheCertificateForALaterStart()
    {
        var leases = CreateLeases(1);
        var leased = leases.Acquire([FirstCertificate]);
        store.Lockable = false;

        leases.Release(leased);
        store.Lockable = true;
        endedOwners.Add(Owner(1));
        _ = CreateLeases(2).Acquire([SecondCertificate]);

        CollectionAssert.AreEqual(new[] { SecondCertificate.Thumbprint }, store.Held.Keys.ToArray());
    }

    [TestMethod]
    public void Acquire_TheStoreCannotBeRead_LeasesNothingAndGivesTheLockBack()
    {
        store.RefuseReading = true;

        var leased = CreateLeases(1).Acquire([FirstCertificate]);

        Assert.IsEmpty(leased);
        Assert.AreEqual(0, store.LocksHeld);
    }

    [TestMethod]
    public void Acquire_TheStoreCannotBeWritten_LeasesNothingAndThrowsNothing()
    {
        store.Held["abandoned"] = ServedIntermediateMark.Write([Owner(1)]);
        endedOwners.Add(Owner(1));
        store.RefuseChanges = true;

        var leased = CreateLeases(2).Acquire([FirstCertificate]);

        Assert.IsEmpty(leased);
        Assert.AreEqual(0, store.LocksHeld);
    }

    [TestMethod]
    public void Release_TheStoreRefusesTheRemoval_ThrowsNothingAndReleasesEveryLease()
    {
        var leases = CreateLeases(1);
        var leased = leases.Acquire([FirstCertificate, SecondCertificate]);
        store.RefuseChanges = true;

        leases.Release(leased);
        store.RefuseChanges = false;
        leases.Release(leases.Acquire([FirstCertificate, SecondCertificate]));

        Assert.IsEmpty(store.Held);
    }

    [TestMethod]
    public void Dispose_TwoSettingsOnTheSameChain_RemoveTheIntermediateOnlyWhenTheLastIsDisposed()
    {
        using var certificate = TestCertificates.CreateEcdsaServerCertificate();
        var leases = CreateLeases(1);
        var first = new ServerTlsSettings(certificate, [FirstCertificate], [], Time, null, leases);
        var second = new ServerTlsSettings(certificate, [FirstCertificate], [], Time, null, leases);

        first.Dispose();
        first.Dispose();
        var heldAfterTheFirst = store.Held.Count;
        second.Dispose();

        Assert.AreEqual(1, heldAfterTheFirst);
        Assert.IsEmpty(store.Held);
    }

    [TestMethod]
    public void Constructor_TheContextCannotBeBuilt_RemovesWhatWasAddedAndRethrows()
    {
        using var certificate = TestCertificates.CreateEcdsaServerCertificate();

        Assert.ThrowsExactly<CryptographicException>(() => new ServerTlsSettings(
            certificate, [FirstCertificate], [], Time, (_, _) => throw new CryptographicException("chain"), CreateLeases(1)));

        Assert.IsEmpty(store.Held);
    }

    private static ServedIntermediateOwner Owner(int processId) => new(processId, 100, "leases");

    private IntermediateStoreLeases CreateLeases(int processId) =>
        new(store, new Lazy<ServedIntermediateOwner>(Owner(processId)), owner => !endedOwners.Contains(owner));

    private ServedIntermediateOwner[] OwnersOf(X509Certificate2 certificate) =>
        [.. ServedIntermediateMark.ReadOwners(store.Held[certificate.Thumbprint])!];
}
