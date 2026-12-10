using System.Text;
using Surl.Content;
using Surl.Extended.Protocol.DnsQuery;
using Surl.Protocol.Abstractions;

namespace Surl.Composition;

/// <summary>
/// The DNS zones' <see cref="ISurlStore.LoadAsync"/> over an <see cref="IStoreFolder"/> (ADR-0200 decision 2,
/// BL-2510), compared with <see cref="SurlServerComposition.LoadDnsZonesAsync"/>.
/// </summary>
[TestClass]
public sealed class DnsZoneStoreLoadTests
{
    private const string FirstZone = "$TTL 3600\n@ IN SOA ns.example.com. host.example.com. 1 7200 3600 1209600 300\nwww IN A 192.0.2.1\n";
    private const string SecondZone = "$TTL 60\n@ IN SOA ns.example.org. host.example.org. 1 7200 3600 1209600 300\nmail IN A 192.0.2.2\n";

    public TestContext TestContext { get; set; } = null!;

    private CancellationToken Token => TestContext.CancellationToken;

    private static string OldFolderPath => Path.Join(InMemoryContentFileSystem.RootPath, ".surl", "dns");

    private static ContentFileSystemStoreFolder NewFolder(InMemoryContentFileSystem fileSystem, bool isDurable) =>
        ContentFileSystemStoreFolder.ForStore(fileSystem, InMemoryContentFileSystem.RootPath, DnsZoneFolderStore.ZoneFolderName, isDurable);

    private static StoreLoadContext ContextOver(IStoreFolder folder) =>
        new(folder, ContentFileSystemStoreFolder.ForStateRoot(new InMemoryContentFileSystem(TimeProvider.System), InMemoryContentFileSystem.RootPath, isDurable: false));

    private async Task<InMemoryContentFileSystem> FileSystemWithAsync(params (string Name, string Text)[] files)
    {
        var fileSystem = new InMemoryContentFileSystem(TimeProvider.System);
        var folder = NewFolder(fileSystem, isDurable: true);
        foreach (var (name, text) in files)
        {
            await folder.WriteReplacingAsync(name, Encoding.UTF8.GetBytes(text), Token);
        }

        return fileSystem;
    }

    [TestMethod]
    public async Task LoadAsync_TwoZoneFiles_YieldsTheZonesTheOldLoaderYields()
    {
        var fileSystem = await FileSystemWithAsync(("example.com.zone", FirstZone), ("example.org.zone", SecondZone), ("notes.txt", "not a zone"));
        fileSystem.CreateDirectory(Path.Join(OldFolderPath, "folder.zone"));
        var (oldZones, oldFailure) = await SurlServerComposition.LoadDnsZonesAsync(new DnsZoneFolder(fileSystem, OldFolderPath), Token);
        var zones = new DnsZoneSet();
        var store = DnsZoneStoreRegistration.ForFolder(zones);

        await store.LoadAsync(ContextOver(NewFolder(fileSystem, isDurable: true)), Token);

        Assert.IsNull(oldFailure);
        Assert.HasCount(2, zones.Apexes);
        CollectionAssert.AreEqual(oldZones!.Apexes.Select(apex => apex.ToString()).ToArray(), zones.Apexes.Select(apex => apex.ToString()).ToArray());
        foreach (var apex in zones.Apexes)
        {
            Assert.AreEqual(oldZones.ExportZone(apex.ToString()), DnsZoneStoreRegistration.ReadZone(zones, apex.ToString(), 1 << 20).Value);
        }
    }

    [TestMethod]
    public async Task LoadAsync_ANonDurableFolder_YieldsNoZone()
    {
        var fileSystem = await FileSystemWithAsync(("example.com.zone", FirstZone));
        var zones = new DnsZoneSet();

        await DnsZoneStoreRegistration.ForFolder(zones).LoadAsync(ContextOver(NewFolder(fileSystem, isDurable: false)), Token);

        Assert.IsEmpty(zones.Apexes);
    }

    [TestMethod]
    public async Task LoadAsync_AMalformedZoneFile_ThrowsWithTheOldLoadersFileAndReason()
    {
        var fileSystem = await FileSystemWithAsync(("example.com.zone", "not a zone\n"));
        var (oldZones, oldFailure) = await SurlServerComposition.LoadDnsZonesAsync(new DnsZoneFolder(fileSystem, OldFolderPath), Token);

        var thrown = await Assert.ThrowsExactlyAsync<StoreLoadException>(
            () => DnsZoneStoreRegistration.ForFolder(new DnsZoneSet()).LoadAsync(ContextOver(NewFolder(fileSystem, isDurable: true)), Token));

        Assert.IsNull(oldZones);
        Assert.AreEqual(Path.Join(OldFolderPath, "example.com.zone"), thrown.FilePath);
        Assert.AreEqual(oldFailure, $"(37) {thrown.Message}");
    }

    [TestMethod]
    public async Task LoadAsync_AFileThatCannotBeRead_ThrowsItsReason()
    {
        foreach (Exception failure in new Exception[] { new IOException("disk gone"), new UnauthorizedAccessException("no access") })
        {
            var folder = new ThrowingFolder(failure);

            var thrown = await Assert.ThrowsExactlyAsync<StoreLoadException>(
                () => DnsZoneStoreRegistration.ForFolder(new DnsZoneSet()).LoadAsync(ContextOver(folder), Token));

            Assert.AreEqual(failure.Message, thrown.Reason);
            Assert.AreEqual(Path.Join("dns-folder", "a.zone"), thrown.FilePath);
        }
    }

    [TestMethod]
    public async Task LoadAsync_AListedFileThatIsGone_YieldsNoZone()
    {
        var zones = new DnsZoneSet();

        await DnsZoneStoreRegistration.ForFolder(zones).LoadAsync(ContextOver(new ThrowingFolder(null)), Token);

        Assert.IsEmpty(zones.Apexes);
    }

    [TestMethod]
    public async Task Store_OverAnExistingSet_ControlsItAsTheEntryDoes()
    {
        var zones = new DnsZoneSet();
        zones.Add("example.com.zone", Encoding.UTF8.GetBytes(FirstZone));
        zones.SeedZone("example.org", SecondZone, keepOnReset: false);
        var store = DnsZoneStoreRegistration.ForFolder(zones);

        var snapshot = await store.TakeSnapshotAsync(1 << 20, Token);
        await store.ResetAsync(Token);
        var afterReset = zones.Apexes.Count;
        await snapshot.RestoreAsync(Token);
        await store.SaveAsync(NewFolder(new InMemoryContentFileSystem(TimeProvider.System), isDurable: true), Token);

        Assert.AreEqual(StoreName.Zones, store.Name);
        Assert.AreEqual("dns", store.FolderName);
        CollectionAssert.AreEqual(new[] { StoreName.Content }, store.LoadsAfter.ToArray());
        Assert.IsEmpty(store.Dependencies);
        Assert.IsEmpty(store.Agreements);
        Assert.HasCount(3, store.Operations);
        Assert.AreEqual(1, afterReset);
        Assert.HasCount(2, zones.Apexes);
    }

    private sealed class ThrowingFolder(Exception? failure) : IStoreFolder
    {
        public bool IsDurable => true;

        public string Description => "dns-folder";

        public Task<Stream?> OpenReadAsync(string path, CancellationToken cancellationToken) =>
            failure is null ? Task.FromResult<Stream?>(null) : throw failure;

        public Task WriteReplacingAsync(string path, ReadOnlyMemory<byte> bytes, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task DeleteAsync(string path, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<IReadOnlyList<string>> ListAsync(string folder, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<string>>(["a.zone"]);
    }
}
