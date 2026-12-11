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
}
