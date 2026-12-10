using Surl.MessageBus;
using Surl.Authentication;
using Surl.Cli;
using Surl.Content;
using Surl.MailStore;
using Surl.Protocol.Abstractions;
using Surl.Protocol.Ldap;

namespace Surl.Composition;

/// <summary>
/// The start loads the service state by walking the store registry in the order the stores' declarations derive
/// (ADR-0200 decisions 3 and 4, BL-2473).
/// </summary>
[TestClass]
public sealed class ServiceStateWalkTests
{
    public TestContext TestContext { get; set; } = null!;

    private CancellationToken Token => TestContext.CancellationToken;

    [TestMethod]
    public async Task LoadServiceStateAsync_MalformedBusAndMailFiles_ReportsTheBusFailure()
    {
        var commandLine = new SurlCommandLine { DataDirectory = "served" };
        var fileSystem = new InMemoryContentFileSystem(TimeProvider.System);
        var busPath = new MessageBusFiles(fileSystem, StateRootOf(commandLine)).RetainedPath;
        var mailPath = new MailStoreFiles(fileSystem, Path.Join(StateRootOf(commandLine), "mail")).IndexPath;
        Write(fileSystem, busPath, "not the header"u8);
        Write(fileSystem, mailPath, "garbage"u8);

        var (state, failure) = await LoadAsync(commandLine, fileSystem);

        Assert.IsNull(state);
        Assert.AreEqual($"(37) Could not read {busPath}: not a message bus file", failure);
    }

    [TestMethod]
    public async Task LoadServiceStateAsync_MalformedMailAndLdapFiles_ReportsTheMailFailure()
    {
        var commandLine = new SurlCommandLine { DataDirectory = "served" };
        var fileSystem = new InMemoryContentFileSystem(TimeProvider.System);
        var mailPath = new MailStoreFiles(fileSystem, Path.Join(StateRootOf(commandLine), "mail")).IndexPath;
        var ldapPath = new LdapDirectoryFile(fileSystem, Path.Join(StateRootOf(commandLine), "ldap")).FilePath;
        Write(fileSystem, mailPath, "garbage"u8);
        Write(fileSystem, ldapPath, "garbage"u8);

        var (state, failure) = await LoadAsync(commandLine, fileSystem);

        Assert.IsNull(state);
        StringAssert.StartsWith(failure, $"(37) Could not read {mailPath}: ");
    }

    [TestMethod]
    public async Task LoadServiceStateAsync_MalformedLdapFile_ReportsTheLdapFailure()
    {
        var commandLine = new SurlCommandLine { DataDirectory = "served" };
        var fileSystem = new InMemoryContentFileSystem(TimeProvider.System);
        var ldapPath = new LdapDirectoryFile(fileSystem, Path.Join(StateRootOf(commandLine), "ldap")).FilePath;
        Write(fileSystem, ldapPath, "garbage"u8);

        var (_, failure) = await LoadAsync(commandLine, fileSystem);

        StringAssert.StartsWith(failure, $"(37) Could not read {ldapPath}: ");
    }

    [TestMethod]
    public async Task ComposeAsync_StartedOverADataDirectory_GetStoreFindsTheTypedStatesInstances()
    {
        MailboxStore? typedMail = null;
        MessageBus.MessageBus? typedBus = null;
        MailboxStore? foundMail = null;
        MessageBus.MessageBus? foundBus = null;
        var probe = new AdditionalProtocolServer(
            new ProtocolServerRegistration(["x-probe"], services =>
            {
                typedMail = services.GetStore<Surl.MailStore.MailboxStore>();
                typedBus = services.GetStore<MessageBus.MessageBus>();
                foundMail = services.GetStore<MailboxStore>();
                foundBus = services.GetStore<MessageBus.MessageBus>();
                return new SchemeOnlyServer("x-probe");
            }),
            []);

        var start = await SurlServerComposition.ComposeAsync(
            StartTestSeams.Parse("http://127.0.0.1:0/"),
            new StartTestSeams().Seams with { AdditionalProtocolServers = [probe] },
            Token);

        await using var serving = start.Serving!;
        Assert.IsNotNull(typedMail);
        Assert.AreSame(typedMail, foundMail);
        Assert.AreSame(typedBus, foundBus);
    }

    [TestMethod]
    public void GetStore_ServicesOverTheStateOfOneStore_FindsTheStoresAndTheServedContent()
    {
        var policy = SurlServerComposition.ComposePolicyWithoutAccounts(TimeProvider.System);
        var services = ComposedServicesOf(policy);

        Assert.IsNotNull(services.GetStore<MailboxStore>());
        Assert.IsNotNull(services.GetStore<ContentStore>());
        Assert.ThrowsExactly<InvalidOperationException>(() => services.GetStore<System.Text.StringBuilder>());
    }

    [TestMethod]
    public void Constructor_TwoServicesOverOneState_ShareTheOneRegisteredContentStore()
    {
        var policy = SurlServerComposition.ComposePolicyWithoutAccounts(TimeProvider.System);
        var first = ComposedServicesOf(policy);
        var second = new ComposedProtocolServices(
            first.GetStore<ContentStore>(),
            new ServiceState(first.Stores, first.ObjectMetadataIndex),
            policy,
            TimeProvider.System,
            new Surl.Protocol.Ssh.SshHostKeySet(),
            Surl.Protocol.Ssh.SshAlgorithmOffer.Default([], false),
            isTlsUpgradeAvailable: false,
            echoesWebSocketMessages: false,
            advertisesHttp3: false);

        Assert.AreSame(first.GetStore<ContentStore>(), second.GetStore<ContentStore>());
    }

    [TestMethod]
    public void RegisterKeyspace_CalledTwice_RegistersOneKeyspaceFoundByGetStore()
    {
        var policy = SurlServerComposition.ComposePolicyWithoutAccounts(TimeProvider.System);
        var services = ComposedServicesOf(policy);

        var first = services.RegisterKeyspace();
        var second = services.RegisterKeyspace();

        Assert.AreSame(first, second);
        Assert.AreSame(first, services.GetStore<Surl.Extended.Protocol.Redis.RedisKeyspace>());
    }

    [TestMethod]
    public async Task ComposeAsync_MailDeliveredAfterStartOverADataDirectory_IsOnDisk()
    {
        var disk = new InMemoryContentFileSystem(TimeProvider.System);
        disk.CreateDirectory(Path.GetFullPath("served"));
        var start = await SurlServerComposition.ComposeAsync(
            StartTestSeams.Parse("--directory", "served", "--allow-anonymous", "http://127.0.0.1:0/"),
            new StartTestSeams().Seams with { DataDirectoryFileSystem = disk },
            Token);
        await using var serving = start.Serving ?? throw new AssertFailedException(string.Join(" ", start.Failure!.Lines));
        var mailFolder = Path.Join(Path.GetFullPath("served"), ".surl", "mail");
        Assert.AreEqual(ContentEntryKind.None, disk.GetEntryKind(Path.Join(mailFolder, MailStoreFiles.IndexFileName)));

        await serving.Stores.SeedMailAsync("b@y", "Subject: s\r\n\r\nbody\r\n"u8.ToArray(), Token);

        Assert.AreEqual(ContentEntryKind.File, disk.GetEntryKind(Path.Join(mailFolder, MailStoreFiles.IndexFileName)));
    }

    [TestMethod]
    public async Task ComposeAsync_RetainedMessagePublishedAfterStartOverADataDirectory_IsOnDisk()
    {
        var disk = new InMemoryContentFileSystem(TimeProvider.System);
        disk.CreateDirectory(Path.GetFullPath("served"));
        var start = await SurlServerComposition.ComposeAsync(
            StartTestSeams.Parse("--directory", "served", "--allow-anonymous", "http://127.0.0.1:0/"),
            new StartTestSeams().Seams with { DataDirectoryFileSystem = disk },
            Token);
        await using var serving = start.Serving ?? throw new AssertFailedException(string.Join(" ", start.Failure!.Lines));
        var retainedPath = new MessageBusFiles(disk, Path.Join(Path.GetFullPath("served"), ".surl")).RetainedPath;
        Assert.AreEqual(ContentEntryKind.None, disk.GetEntryKind(retainedPath));

        await serving.Stores.SeedPublishAsync(new BusMessage("a/b", "kept"u8.ToArray()) { Retain = true }, Token);

        Assert.AreEqual(ContentEntryKind.File, disk.GetEntryKind(retainedPath));
    }

    [TestMethod]
    public async Task RunAsync_StoresRegisteredAgainstTheirOrder_LoadsEachAfterWhatItLoadsAfter()
    {
        var loadedNames = new List<string>();
        var registry = new StoreRegistry();
        registry.Add(new CustomStore("late", ["early"], loadedNames));
        registry.Add(new CustomStore("early", [], loadedNames));

        var failure = await WalkOf(registry, "served").RunAsync(Token);

        Assert.IsNull(failure);
        CollectionAssert.AreEqual(new[] { "early", "late" }, loadedNames);
    }

    [TestMethod]
    public async Task RunAsync_ALaterWalk_LoadsOnlyTheStoresAddedSince()
    {
        var loadedNames = new List<string>();
        var registry = new StoreRegistry();
        var walk = WalkOf(registry, "served");
        registry.Add(new CustomStore("first", [], loadedNames));
        await walk.RunAsync(Token);
        registry.Add(new CustomStore("second", ["first"], loadedNames));

        var failure = await walk.RunAsync(Token);

        Assert.IsNull(failure);
        CollectionAssert.AreEqual(new[] { "first", "second" }, loadedNames);
    }

    [TestMethod]
    public async Task RunAsync_AStoreLoadsAfterAnUnregisteredStore_RefusesWithTheOptionExitCodeText()
    {
        var registry = new StoreRegistry();
        registry.Add(new CustomStore("lonely", ["missing"], []));

        var failure = await WalkOf(registry, "served").RunAsync(Token);

        StringAssert.StartsWith(failure, "(2) ");
        StringAssert.Contains(failure, "missing");
    }

    [TestMethod]
    public async Task RunAsync_AStoreThatCannotReadAFile_StopsAtItWith37()
    {
        var loadedNames = new List<string>();
        var registry = new StoreRegistry();
        registry.Add(new CustomStore("broken", [], loadedNames) { Failure = new StoreLoadException("some/file", "bad bytes") });
        registry.Add(new CustomStore("after", ["broken"], loadedNames));

        var failure = await WalkOf(registry, "served").RunAsync(Token);

        Assert.AreEqual("(37) Could not read some/file: bad bytes", failure);
        Assert.AreEqual(0, loadedNames.Count);
    }

    [TestMethod]
    public async Task RunAsync_DataDirectoryAndAFolderName_GivesTheStoreItsDurableFolderUnderDotSurl()
    {
        var registry = new StoreRegistry();
        var named = new CustomStore("named", [], []) { Folder = "chosen" };
        var unnamed = new CustomStore("unnamed", ["named"], []);
        registry.Add(named);
        registry.Add(unnamed);

        await WalkOf(registry, "served").RunAsync(Token);

        var dotSurl = Path.Join(Path.GetFullPath("served"), ".surl");
        Assert.AreEqual(Path.Join(dotSurl, "chosen"), named.Context!.Folder.Description);
        Assert.AreEqual(Path.Join(dotSurl, "unnamed"), unnamed.Context!.Folder.Description);
        Assert.AreEqual(dotSurl, unnamed.Context.StateRoot.Description);
        Assert.IsTrue(unnamed.Context.Folder.IsDurable);
    }

    [TestMethod]
    public async Task RunAsync_NoDataDirectory_GivesTheStoreANonDurableFolder()
    {
        var registry = new StoreRegistry();
        var store = new CustomStore("memory", [], []);
        registry.Add(store);

        await WalkOf(registry, null).RunAsync(Token);

        Assert.IsFalse(store.Context!.Folder.IsDurable);
    }

    [TestMethod]
    public async Task LoadedServiceStore_BeforeAndAfterItsLoad_HoldsItselfThenWhatTheLoadMade()
    {
        ISurlStore store = new LoadedServiceStore<string>(
            new StoreName("loaded"), [], (_, _) => Task.FromResult<(string?, string?)>(("made", null)));
        var context = new StoreLoadContext(
            ContentFileSystemStoreFolder.ForStore(new InMemoryContentFileSystem(TimeProvider.System), "/x", "loaded", false),
            ContentFileSystemStoreFolder.ForStateRoot(new InMemoryContentFileSystem(TimeProvider.System), "/x", false));

        Assert.AreSame(store, store.Instance);
        await store.LoadAsync(context, Token);

        Assert.AreEqual("made", store.Instance);
        Assert.AreEqual("loaded", store.Name.Text);
        Assert.AreEqual(0, store.Dependencies.Count);
        Assert.AreEqual(0, store.LoadsAfter.Count);
        Assert.AreEqual(0, store.Agreements.Count);
        Assert.IsNull(store.FolderName);
        await store.SaveAsync(context.Folder, Token);
        await Assert.ThrowsExactlyAsync<NotSupportedException>(() => store.ResetAsync(Token));
        await Assert.ThrowsExactlyAsync<NotSupportedException>(() => store.TakeSnapshotAsync(0, Token));
    }

    [TestMethod]
    public async Task LoadedServiceStore_ALoadThatFails_ThrowsItsMessage()
    {
        var store = new LoadedServiceStore<string>(
            new StoreName("failing"), [], (_, _) => Task.FromResult<(string?, string?)>((null, "(37) nope")));
        var context = new StoreLoadContext(
            ContentFileSystemStoreFolder.ForStore(new InMemoryContentFileSystem(TimeProvider.System), "/x", "failing", false),
            ContentFileSystemStoreFolder.ForStateRoot(new InMemoryContentFileSystem(TimeProvider.System), "/x", false));

        var failure = await Assert.ThrowsExactlyAsync<ServiceStateLoadException>(() => store.LoadAsync(context, Token));

        Assert.AreEqual("(37) nope", failure.Message);
    }

    [TestMethod]
    public void AddBuiltIn_ABuiltInName_IsAcceptedOnceAndAddStillRefusesIt()
    {
        var registry = new StoreRegistry();
        var store = new LoadedServiceStore<string>(StoreName.Bus, [], (_, _) => Task.FromResult<(string?, string?)>(("x", null)));

        registry.AddBuiltIn(store);

        Assert.AreSame(store, registry.Find(StoreName.Bus));
        Assert.ThrowsExactly<StoreRegistrationException>(() => registry.AddBuiltIn(store));
        Assert.ThrowsExactly<StoreRegistrationException>(() => registry.Add(store));
        Assert.ThrowsExactly<StoreRegistrationException>(
            () => registry.AddBuiltIn(new LoadedServiceStore<string>(default, [], (_, _) => Task.FromResult<(string?, string?)>(("x", null)))));
    }

    private ComposedProtocolServices ComposedServicesOf(AuthenticationPolicy policy) =>
        new(
            SurlServerComposition.ComposeContentStore(new SurlCommandLine(), TimeProvider.System),
            ServiceState.Of(
                new MessageBus.MessageBus(TimeProvider.System),
                new MailboxStore([], allowAnonymous: false, TimeProvider.System),
                new LdapProtocolServer(policy, policy, TimeProvider.System),
                new ObjectMetadataIndex(new InMemoryContentFileSystem(TimeProvider.System), "served", persists: false)),
            policy,
            TimeProvider.System,
            new Surl.Protocol.Ssh.SshHostKeySet(),
            Surl.Protocol.Ssh.SshAlgorithmOffer.Default([], false),
            isTlsUpgradeAvailable: false,
            echoesWebSocketMessages: false,
            advertisesHttp3: false);

    private static string StateRootOf(SurlCommandLine commandLine) =>
        Path.Join(Path.GetFullPath(commandLine.DataDirectory!), ".surl");

    private static StoreLoadWalk WalkOf(StoreRegistry registry, string? dataDirectory) =>
        new(registry, new InMemoryContentFileSystem(TimeProvider.System), dataDirectory);

    private async Task<(ServiceState? State, string? FailureMessage)> LoadAsync(SurlCommandLine commandLine, IContentFileSystem fileSystem)
    {
        var policy = SurlServerComposition.ComposePolicyWithoutAccounts(TimeProvider.System);
        return await SurlServerComposition.LoadServiceStateAsync(
            commandLine,
            fileSystem,
            policy,
            [],
            isTlsUpgradeAvailable: false,
            TimeProvider.System,
            DiscardingSurlEventPublisher.Instance,
            EmptyFaultPlan.Instance,
            Token);
    }

    private static void Write(InMemoryContentFileSystem fileSystem, string path, ReadOnlySpan<byte> bytes)
    {
        fileSystem.CreateDirectory(Path.GetDirectoryName(path)!);
        using var file = fileSystem.CreateFileForAsyncWrite(path);
        file.Write(bytes);
    }

    private sealed class SchemeOnlyServer(string scheme) : IConnectionProtocolServer
    {
        public IReadOnlyList<string> Schemes { get; } = [scheme];

        public Task ServeAsync(IConnection connection, ExchangeContext context) => Task.CompletedTask;
    }

    private sealed class CustomStore(string name, string[] loadsAfter, List<string> loadedNames) : ISurlStore
    {
        public StoreName Name { get; } = new(name);

        public IReadOnlyList<StoreName> Dependencies => [];

        public IReadOnlyList<StoreName> LoadsAfter { get; } = [.. loadsAfter.Select(other => new StoreName(other))];

        public IReadOnlyList<StoreAgreement> Agreements => [];

        public string? FolderName => Folder;

        public string? Folder { get; init; }

        public StoreLoadException? Failure { get; init; }

        public StoreLoadContext? Context { get; private set; }

        public Task ResetAsync(CancellationToken cancellationToken) => Task.CompletedTask;

        public Task<StoreSnapshot> TakeSnapshotAsync(long remainingBytes, CancellationToken cancellationToken) =>
            Task.FromResult(new StoreSnapshot(0, _ => Task.CompletedTask));

        public Task LoadAsync(StoreLoadContext context, CancellationToken cancellationToken)
        {
            Context = context;
            if (Failure is not null)
            {
                throw Failure;
            }

            loadedNames.Add(name);
            return Task.CompletedTask;
        }

        public Task SaveAsync(IStoreFolder folder, CancellationToken cancellationToken) => Task.CompletedTask;
    }
}
