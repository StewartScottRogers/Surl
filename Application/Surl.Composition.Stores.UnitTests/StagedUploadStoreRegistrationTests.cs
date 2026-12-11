using Surl.Content;
using Surl.Core;
using Surl.Extended.Protocol.AzureStorage;
using Surl.Extended.Protocol.GoogleCloudStorage;
using Surl.Extended.Protocol.OciRegistry;
using Surl.Extended.Protocol.S3;
using Surl.Protocol.Abstractions;

namespace Surl.Composition.Stores;

/// <summary>
/// The S3, Azure Storage, Google Cloud Storage and OCI registry upload stores built over servers made directly, with no server
/// started (ADR-0167 decisions 2, 3 and 5, ADR-0206, BL-2574): none registered without a server, reset and restore published
/// under the server's scheme, and a content store on disk refused.
/// </summary>
[TestClass]
public sealed class StagedUploadStoreRegistrationTests
{
    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public void For_NoServers_IsNull()
    {
        var content = InMemoryContent();
        var events = new SurlEventStream(TimeProvider.System);

        Assert.IsNull(S3UploadStoreRegistration.For([], content, events));
        Assert.IsNull(AzureStagedUploadStoreRegistration.For([], content, events));
        Assert.IsNull(GcsStagedUploadStoreRegistration.For([], content, events));
        Assert.IsNull(OciUploadStoreRegistration.For([], content, events));
        Assert.IsNull(OciTokenStoreRegistration.For([], events));
    }

    [TestMethod]
    public async Task S3Store_ResetAndRestore_PublishOneUploadsChangeEachNamedS3AndSnapshotHoldsNothing() =>
        await AssertResetAndRestoreAsync(
            (content, events) => S3UploadStoreRegistration.For([new S3ProtocolServer(content, Index(), TestAuthenticationPolicy.AllowingAnonymous(), TimeProvider.System)], content, events)!,
            StoreKind.Uploads,
            "s3");

    [TestMethod]
    public async Task AzureStore_ResetAndRestore_PublishOneUploadsChangeEachNamedAzureAndSnapshotHoldsNothing() =>
        await AssertResetAndRestoreAsync(
            (content, events) => AzureStagedUploadStoreRegistration.For([new AzureStorageProtocolServer(content, Index(), TestAuthenticationPolicy.AllowingAnonymous(), TimeProvider.System)], content, events)!,
            StoreKind.Uploads,
            "azure");

    [TestMethod]
    public async Task GcsStore_ResetAndRestore_PublishOneUploadsChangeEachNamedGcsAndSnapshotHoldsNothing() =>
        await AssertResetAndRestoreAsync(
            (content, events) => GcsStagedUploadStoreRegistration.For([new GoogleCloudStorageProtocolServer(content, Index(), TestAuthenticationPolicy.AllowingAnonymous(), TimeProvider.System)], content, events)!,
            StoreKind.Uploads,
            "gcs");

    [TestMethod]
    public async Task OciStore_ResetAndRestore_PublishOneUploadsChangeEachNamedOciAndSnapshotHoldsNothing() =>
        await AssertResetAndRestoreAsync(
            (content, events) => OciUploadStoreRegistration.For([new OciRegistryProtocolServer(content, Index(), TestAuthenticationPolicy.AllowingAnonymous(), TimeProvider.System)], content, events)!,
            StoreKind.Uploads,
            "oci");

    [TestMethod]
    public async Task OciTokenStore_ResetAndRestore_PublishOneSessionsChangeEachNamedOciAndSnapshotHoldsNothing() =>
        await AssertResetAndRestoreAsync(
            (content, events) => OciTokenStoreRegistration.For([new OciRegistryProtocolServer(content, Index(), TestAuthenticationPolicy.AllowingAnonymous(), TimeProvider.System)], events)!,
            StoreKind.Sessions,
            "oci");

    [TestMethod]
    public async Task For_ADiskBackedContentStore_RefusesResetAndSnapshot()
    {
        var directory = Path.Join(Path.GetTempPath(), "surl-uploads-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            var content = new ContentStore(directory, new DiskContentFileSystem(), new ContentExposureOptions());
            var events = new SurlEventStream(TimeProvider.System);
            var policy = TestAuthenticationPolicy.AllowingAnonymous();
            DelegateStoreAdapter[] registrations =
            [
                S3UploadStoreRegistration.For([new S3ProtocolServer(content, Index(), policy, TimeProvider.System)], content, events)!,
                AzureStagedUploadStoreRegistration.For([new AzureStorageProtocolServer(content, Index(), policy, TimeProvider.System)], content, events)!,
                GcsStagedUploadStoreRegistration.For([new GoogleCloudStorageProtocolServer(content, Index(), policy, TimeProvider.System)], content, events)!,
                OciUploadStoreRegistration.For([new OciRegistryProtocolServer(content, Index(), policy, TimeProvider.System)], content, events)!,
            ];

            foreach (var registration in registrations)
            {
                await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => registration.ResetAsync(TestContext.CancellationToken));
                await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => registration.TakeSnapshotAsync(long.MaxValue, TestContext.CancellationToken));
            }
        }
        finally
        {
            Directory.Delete(directory, true);
        }
    }

    private async Task AssertResetAndRestoreAsync(Func<ContentStore, SurlEventStream, DelegateStoreAdapter> build, StoreName store, string name)
    {
        await using var instance = TestStoreInstance.Create(additionalStoresOverEvents: [events => build(InMemoryContent(), events)]);
        await using var subscription = instance.Events.Subscribe(new SurlEventSubscriptionOptions());

        var snapshot = await instance.Stores.TakeSnapshotAsync(store, TestContext.CancellationToken);
        await instance.Stores.ResetAsync(store, TestContext.CancellationToken);
        await instance.Stores.RestoreAsync(snapshot, TestContext.CancellationToken);

        Assert.AreEqual(0, snapshot.ByteCount);
        CollectionAssert.AreEqual(
            new (StoreName, StoreChangeName, string?)[] { (store, StoreChange.Reset, name), (store, StoreChange.Restored, name) },
            TestStoreChanges.Drain(subscription).Select(change => (change.Store, change.Change, change.Name)).ToArray());
    }

    private static ContentStore InMemoryContent() =>
        new(InMemoryContentFileSystem.RootPath, new InMemoryContentFileSystem(TimeProvider.System), new ContentExposureOptions());

    private static ObjectMetadataIndex Index() =>
        new(new InMemoryContentFileSystem(TimeProvider.System), InMemoryContentFileSystem.RootPath, false);
}
