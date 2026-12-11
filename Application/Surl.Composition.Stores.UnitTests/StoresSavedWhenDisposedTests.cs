using Surl.Content;

namespace Surl.Composition.Stores;

/// <summary><see cref="StoresSavedWhenDisposed"/>: saves on disposal, keeps each failure, and ignores cancellation.</summary>
[TestClass]
public sealed class StoresSavedWhenDisposedTests
{
    [TestMethod]
    public async Task Failures_BeforeDisposal_IsEmpty()
    {
        var saved = new StoresSavedWhenDisposed(new ComposedStores(new StoreRegistry()));

        Assert.IsEmpty(saved.Failures);
        await saved.DisposeAsync();
    }

    [TestMethod]
    public async Task DisposeAsync_AStoreThatCannotBeSaved_KeepsItsLineAndStillSavesTheOthers()
    {
        var disk = new InMemoryContentFileSystem(TimeProvider.System);
        var registry = new StoreRegistry();
        registry.Add(new CalendarTestStore("broken") { SaveFailure = new IOException("disk full") });
        registry.Add(new CalendarTestStore("kept", "broken") { Entries = ["lunch"] });
        var stores = new ComposedStores(registry).SavingInto(disk, "served");
        var saved = new StoresSavedWhenDisposed(stores);

        await saved.DisposeAsync();

        var line = saved.Failures.Single();
        StringAssert.StartsWith(line, "(23) Could not write ");
        StringAssert.EndsWith(line, ": disk full");
        Assert.AreEqual(ContentEntryKind.File, disk.GetEntryKind(Path.Join(Path.GetFullPath("served"), ".surl", "kept", "entries")));
    }

    [TestMethod]
    public async Task DisposeAsync_WithoutADataDirectory_LeavesFailuresEmpty()
    {
        var registry = new StoreRegistry();
        registry.Add(new CalendarTestStore("calendar"));
        var saved = new StoresSavedWhenDisposed(new ComposedStores(registry));

        await saved.DisposeAsync();

        Assert.IsEmpty(saved.Failures);
    }
}
