using Surl.Protocol.Abstractions;

namespace Surl.Composition.Stores;

/// <summary>
/// <see cref="StoreRegistry"/>: adding, refusing, finding by name and finding by type (ADR-0200, decision 4;
/// BL-2471), over test-only stores, with no network.
/// </summary>
[TestClass]
public sealed class StoreRegistryTests
{
    [TestMethod]
    public void Add_StoresInOrder_ListsThemInRegistrationOrderWithTheirHeldState()
    {
        var registry = new StoreRegistry();
        var calendar = new TestStore("calendar");
        var notes = new TestStore("notes");

        registry.Add(calendar);
        registry.Add(notes, isHeld: false);

        CollectionAssert.AreEqual(new ISurlStore[] { calendar, notes }, registry.Stores.ToArray());
        Assert.IsTrue(registry.IsHeld(new StoreName("calendar")));
        Assert.IsFalse(registry.IsHeld(new StoreName("notes")));
        Assert.IsFalse(registry.IsHeld(new StoreName("absent")));
    }

    [TestMethod]
    public void Add_NullStore_Throws()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => new StoreRegistry().Add(null!));
    }

    [TestMethod]
    public void Add_ADuplicateName_IsRefusedWithTheTwiceText()
    {
        var registry = new StoreRegistry();
        registry.Add(new TestStore("calendar"));

        var refusal = Assert.ThrowsExactly<StoreRegistrationException>(() => registry.Add(new TestStore("calendar")));

        Assert.AreEqual("The store 'calendar' is registered twice.", refusal.Message);
        Assert.AreEqual(new StoreName("calendar"), refusal.Store);
        Assert.HasCount(1, registry.Stores);
    }

    [TestMethod]
    public void Add_ADefaultName_IsRefused()
    {
        var refusal = Assert.ThrowsExactly<StoreRegistrationException>(
            () => new StoreRegistry().Add(new TestStore(default(StoreName))));

        Assert.AreEqual("A store needs a name; default(StoreName) is not one.", refusal.Message);
        Assert.AreEqual(default, refusal.Store);
    }

    [TestMethod]
    public void Add_ABuiltInName_IsRefusedWhetherOrNotTheStoreIsHeld()
    {
        var registry = new StoreRegistry();

        var refusal = Assert.ThrowsExactly<StoreRegistrationException>(
            () => registry.Add(new TestStore(StoreName.Mail), isHeld: false));

        Assert.AreEqual("The store name 'mail' is a built-in store's.", refusal.Message);
        Assert.IsEmpty(registry.Stores);
    }

    [TestMethod]
    public void Add_TheServedContentName_IsRefusedAsABuiltInStores()
    {
        var registry = new StoreRegistry();

        var refusal = Assert.ThrowsExactly<StoreRegistrationException>(() => registry.Add(new TestStore("served_content")));

        Assert.AreEqual("The store name 'served_content' is a built-in store's.", refusal.Message);
    }

    [TestMethod]
    [DataRow("bus")]
    [DataRow("mail")]
    [DataRow("ldap")]
    [DataRow("objects")]
    [DataRow("dns")]
    [DataRow("amqp0")]
    [DataRow("lock")]
    [DataRow("owners")]
    [DataRow("links")]
    [DataRow("accounts")]
    [DataRow("proxy_accounts")]
    public void Add_AStoreWhoseFolderIsABuiltInStores_IsRefused(string folder)
    {
        var registry = new StoreRegistry();

        var refusal = Assert.ThrowsExactly<StoreRegistrationException>(
            () => registry.Add(new CalendarTestStore("calendar") { FolderName = folder }));

        Assert.AreEqual($"The store 'calendar' has the folder name '{folder}', which a built-in store uses.", refusal.Message);
        Assert.IsEmpty(registry.Stores);
    }

    [TestMethod]
    [DataRow("lock")]
    [DataRow("objects")]
    [DataRow("amqp0")]
    public void Add_AStoreNamedLikeABuiltInStoresFolder_IsRefused(string name)
    {
        var refusal = Assert.ThrowsExactly<StoreRegistrationException>(() => new StoreRegistry().Add(new CalendarTestStore(name)));

        Assert.AreEqual($"The store '{name}' has the folder name '{name}', which a built-in store uses.", refusal.Message);
    }

    [TestMethod]
    [DataRow("..")]
    [DataRow(".")]
    [DataRow("a/b")]
    [DataRow("Calendar")]
    [DataRow("hidden-share-names")]
    public void Add_AStoreWhoseFolderIsNotAStoreName_IsRefused(string folder)
    {
        var refusal = Assert.ThrowsExactly<StoreRegistrationException>(
            () => new StoreRegistry().Add(new CalendarTestStore("calendar") { FolderName = folder }));

        StringAssert.StartsWith(refusal.Message, $"The store 'calendar' has the folder name '{folder}', which is not snake_case ASCII");
    }

    [TestMethod]
    public void Add_AStoreWithItsOwnFolder_IsRegistered()
    {
        var registry = new StoreRegistry();

        registry.Add(new CalendarTestStore("calendar") { FolderName = "calendar_files" });

        Assert.HasCount(1, registry.Stores);
    }

    [TestMethod]
    public void Find_ByName_FindsARegisteredStoreAndMissesAnother()
    {
        var registry = new StoreRegistry();
        var calendar = new TestStore("calendar");
        registry.Add(calendar);

        Assert.AreSame(calendar, registry.Find(new StoreName("calendar")));
        Assert.IsNull(registry.Find(new StoreName("notes")));
    }

    [TestMethod]
    public void GetStore_OneStoreIsAT_ReturnsItsInstance()
    {
        var registry = new StoreRegistry();
        var calendar = new CalendarStore("calendar");
        registry.Add(new TestStore("notes"));
        registry.Add(calendar);

        Assert.AreSame(calendar, registry.GetStore<CalendarStore>());
    }

    [TestMethod]
    public void GetStore_ARegistrationWrappingADomainObject_ReturnsTheDomainObject()
    {
        var registry = new StoreRegistry();
        var domainObject = new DomainObject();
        registry.Add(new WrappingStore("wrapped", domainObject));

        Assert.AreSame(domainObject, registry.GetStore<DomainObject>());
    }

    [TestMethod]
    public void FindHeld_AHeldStoreIsAT_ReturnsItAndAnUnheldOrAbsentOneIsNull()
    {
        var registry = new StoreRegistry();
        var held = new CalendarStore("calendar");
        registry.Add(new WrappingStore("wrapped", new DomainObject()), isHeld: false);
        registry.Add(held);

        Assert.AreSame(held, registry.FindHeld<CalendarStore>());
        Assert.IsNull(registry.FindHeld<DomainObject>());
        Assert.IsNull(new StoreRegistry().FindHeld<CalendarStore>());
    }

    [TestMethod]
    public void GetStore_NoStoreIsAT_Refuses()
    {
        var registry = new StoreRegistry();
        registry.Add(new TestStore("notes"));

        var refusal = Assert.ThrowsExactly<InvalidOperationException>(registry.GetStore<CalendarStore>);

        Assert.AreEqual("No registered store is of the requested type.", refusal.Message);
    }

    [TestMethod]
    public void GetStore_TwoStoresAreAT_RefusesAndNamesBoth()
    {
        var registry = new StoreRegistry();
        registry.Add(new CalendarStore("first"));
        registry.Add(new CalendarStore("second"));

        var refusal = Assert.ThrowsExactly<InvalidOperationException>(registry.GetStore<CalendarStore>);

        Assert.AreEqual("More than one registered store is of the requested type: first, second.", refusal.Message);
    }

    [TestMethod]
    public void RegistrySourceFile_UsesNoReflection()
    {
        var source = File.ReadAllText(FindRegistrySource());

        Assert.DoesNotContain("GetType()", source);
        Assert.DoesNotContain("typeof(", source);
        Assert.DoesNotContain("Activator", source);
    }

    private static string FindRegistrySource()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            var candidate = Path.Combine(
                directory.FullName, "Application", "Surl.Composition.Stores.UnitLibrary", "StoreRegistry.cs");
            if (File.Exists(candidate))
            {
                return candidate;
            }

            directory = directory.Parent;
        }

        throw new FileNotFoundException("StoreRegistry.cs was not found above the test output folder.");
    }

    private class TestStore(StoreName name) : ISurlStore
    {
        public TestStore(string name)
            : this(new StoreName(name))
        {
        }

        public StoreName Name => name;

        public IReadOnlyList<StoreName> Dependencies => [];

        public IReadOnlyList<StoreName> LoadsAfter => [];

        public IReadOnlyList<StoreAgreement> Agreements => [];

        public string? FolderName => null;

        public Task ResetAsync(CancellationToken cancellationToken) => Task.CompletedTask;

        public Task<StoreSnapshot> TakeSnapshotAsync(long remainingBytes, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task LoadAsync(StoreLoadContext context, CancellationToken cancellationToken) => Task.CompletedTask;

        public Task SaveAsync(IStoreFolder folder, CancellationToken cancellationToken) => Task.CompletedTask;
    }

    private sealed class CalendarStore(string name) : TestStore(name);

    private sealed class DomainObject;

    private sealed class WrappingStore(string name, DomainObject domainObject) : TestStore(name), ISurlStore
    {
        object ISurlStore.Instance => domainObject;
    }
}
