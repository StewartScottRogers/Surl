using Surl.Content;
using Surl.Protocol.Abstractions;

namespace Surl.Composition.Stores;

/// <summary>
/// <see cref="SameNameStores.Combine"/> joins the registrations that share one store name: none gives none, and one is
/// itself (ADR-0167 decision 3).
/// </summary>
[TestClass]
public sealed class SameNameStoresTests
{
    [TestMethod]
    public void Combine_NoRegistrations_IsNull()
    {
        Assert.IsNull(SameNameStores.Combine(StoreKind.Uploads, null, null));
    }

    [TestMethod]
    public void Combine_OneRegistration_IsThatRegistration()
    {
        var only = new DelegateStoreAdapter(StoreKind.Uploads, _ => Task.CompletedTask, (_, _) => Task.FromResult(new TakenSnapshot(StoreKind.Uploads, 0, _ => Task.CompletedTask)));

        Assert.AreSame(only, SameNameStores.Combine(StoreKind.Uploads, null, only));
    }

    [TestMethod]
    public async Task Combine_Saving_SavesEachRegistrationInOrderPastOneWithNothingToSave()
    {
        List<string> saved = [];
        var combined = SameNameStores.Combine(StoreKind.Sessions, Saving(saved, "first"), Unsaved(), Saving(saved, "second"))!;
        var folder = ContentFileSystemStoreFolder.ForStore(new InMemoryContentFileSystem(TimeProvider.System), "served", "sessions", isDurable: true);

        await combined.SaveAsync(folder, CancellationToken.None);

        CollectionAssert.AreEqual(new[] { "first", "second" }, saved);
    }

    [TestMethod]
    public void Combine_Operations_DescribesEachRegistrationsInOrderPastOneWithNone()
    {
        var combined = SameNameStores.Combine(StoreKind.Uploads, Describing("first"), Unsaved(), Describing("second"))!;

        CollectionAssert.AreEqual(new[] { "first", "second" }, combined.Operations.Select(operation => operation.Name).ToArray());
    }

    private static DelegateStoreAdapter Describing(string operationName) =>
        new(StoreKind.Uploads, _ => Task.CompletedTask, (_, _) => Task.FromResult(new TakenSnapshot(StoreKind.Uploads, 0, _ => Task.CompletedTask)))
        {
            Operations = [new(operationName, StoreOperationKind.List, "Lists.", [], (_, _, _) => Task.CompletedTask)],
        };

    private static DelegateStoreAdapter Unsaved() =>
        new(StoreKind.Sessions, _ => Task.CompletedTask, (_, _) => Task.FromResult(new TakenSnapshot(StoreKind.Sessions, 0, _ => Task.CompletedTask)));

    private static DelegateStoreAdapter Saving(List<string> saved, string name) =>
        new(StoreKind.Sessions, _ => Task.CompletedTask, (_, _) => Task.FromResult(new TakenSnapshot(StoreKind.Sessions, 0, _ => Task.CompletedTask)))
        {
            SaveIntoAsync = (_, _) =>
            {
                saved.Add(name);
                return Task.CompletedTask;
            },
        };
}
