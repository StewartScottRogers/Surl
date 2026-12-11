using System.Text;
using Surl.Authentication;
using Surl.Content;
using Surl.Core;
using Surl.Cryptography.Srp;
using Surl.Extended.Protocol.DnsQuery;
using Surl.Extended.Protocol.Redis;
using Surl.MailStore;
using Surl.Protocol.Abstractions;
using Surl.Protocol.Ldap;
using Surl.TlsSrp;

namespace Surl.Composition.Stores;

/// <summary>
/// One in-memory instance's core stores, event stream and fault plan, built directly the way a started server builds them
/// and held in a <see cref="ComposedStores"/>, so a test of the stores starts no server (ADR-0206, BL-2569).
/// </summary>
internal sealed class TestStoreInstance : IAsyncDisposable
{
    private TestStoreInstance(
        InMemoryContentFileSystem files,
        SurlEventStream events,
        FaultPlan faults,
        ContentStore content,
        MailboxStore mail,
        MessageBus.MessageBus bus,
        AccountBook accounts,
        ObjectMetadataIndex metadataIndex,
        IReadOnlyList<ISurlStore> additionalStores,
        AccountBook? proxyAccounts)
    {
        Files = files;
        Events = events;
        Faults = faults;
        Content = content;
        Mail = mail;
        Bus = bus;
        Accounts = accounts;
        MetadataIndex = metadataIndex;
        ProxyAccounts = proxyAccounts;
        Stores = TestComposedStores.Create(
            content, metadataIndex, mail, bus, accounts, additionalRegistrations: additionalStores, proxyAccounts: proxyAccounts, events: events);
    }

    /// <summary>Gets the file system the content store serves.</summary>
    public InMemoryContentFileSystem Files { get; }

    /// <summary>Gets the instance's event stream.</summary>
    public SurlEventStream Events { get; }

    /// <summary>Gets the instance's fault plan.</summary>
    public FaultPlan Faults { get; }

    /// <summary>Gets the content store.</summary>
    public ContentStore Content { get; }

    /// <summary>Gets the mail store.</summary>
    public MailboxStore Mail { get; }

    /// <summary>Gets the message bus.</summary>
    public MessageBus.MessageBus Bus { get; }

    /// <summary>Gets the account book.</summary>
    public AccountBook Accounts { get; }

    /// <summary>Gets the proxy account book, or <see langword="null"/> when the instance has no proxy accounts.</summary>
    public AccountBook? ProxyAccounts { get; }

    /// <summary>Gets the content store's object metadata index.</summary>
    public ObjectMetadataIndex MetadataIndex { get; }

    /// <summary>Gets the stores, as a test reads and changes them.</summary>
    public ComposedStores Stores { get; }

    /// <summary>
    /// Builds an instance whose core stores publish on the instance's one event stream and answer to its one fault plan.
    /// </summary>
    /// <param name="allowAnonymous">Whether the mail store accepts a recipient with no account.</param>
    /// <param name="accounts">The accounts, as <c>-u name:password</c> would give them.</param>
    /// <param name="timeProvider">The clock; the system clock when <see langword="null"/>.</param>
    /// <param name="files">The file system the content store serves; a new in-memory one when <see langword="null"/>.</param>
    /// <param name="additionalStores">Stores registered after the core stores.</param>
    /// <param name="deliveredTo">Whether the mail store stamps a <c>Delivered-To</c> header.</param>
    /// <param name="withDirectory">Whether an empty LDAP directory store is registered, as serving <c>ldap</c> does.</param>
    /// <param name="withZones">Whether an empty DNS zone store is registered, as serving <c>dns</c> does.</param>
    /// <param name="maxUploadBytes">The largest upload, message and file, as <c>--max-filesize</c> gives it; 0 for no limit.</param>
    /// <param name="withKeyspace">Whether an empty Redis keyspace store is registered, as serving <c>redis</c> does.</param>
    /// <param name="proxyAccounts">The proxy accounts, as <c>-U name:password</c> would give them; none registers no proxy account store.</param>
    /// <param name="tlsSrpAccounts">The TLS-SRP accounts; none registers no TLS-SRP account store.</param>
    /// <param name="tlsSrpSalts">Draws the salt of a TLS-SRP account added later; the cryptographic source when <see langword="null"/>.</param>
    /// <param name="additionalStoresOverEvents">Builds stores that publish on the instance's event stream, registered after <paramref name="additionalStores"/>.</param>
    /// <returns>The instance.</returns>
    public static TestStoreInstance Create(
        bool allowAnonymous = false,
        IReadOnlyList<Account>? accounts = null,
        TimeProvider? timeProvider = null,
        InMemoryContentFileSystem? files = null,
        IReadOnlyList<ISurlStore>? additionalStores = null,
        bool deliveredTo = false,
        bool withDirectory = false,
        bool withZones = false,
        bool withKeyspace = false,
        long maxUploadBytes = 0,
        IReadOnlyList<Account>? proxyAccounts = null,
        TlsSrpAccounts? tlsSrpAccounts = null,
        IIdentifierRandom? tlsSrpSalts = null,
        IReadOnlyList<Func<SurlEventStream, ISurlStore>>? additionalStoresOverEvents = null)
    {
        var clock = timeProvider ?? TimeProvider.System;
        var fileSystem = files ?? new InMemoryContentFileSystem(clock);
        var events = new SurlEventStream(clock);
        var faults = new FaultPlan();
        var accountList = accounts ?? [];
        var content = new ContentStore(
            InMemoryContentFileSystem.RootPath, fileSystem, new ContentExposureOptions { MaxUploadBytes = maxUploadBytes }, [], [], events, faults);
        var mail = new MailboxStore(
            accountList.Select(account => account.UserName), allowAnonymous, clock, maxUploadBytes, events: events, faults: faults)
        {
            DeliveredToEnabled = deliveredTo,
        };
        var bus = new MessageBus.MessageBus(clock, maxMessageBytes: maxUploadBytes > 0 ? maxUploadBytes : long.MaxValue, events: events, faults: faults);
        var accountBook = new AccountBook(accountList, events);
        var metadataIndex = new ObjectMetadataIndex(fileSystem, content.ServedRoot, persists: false);
        List<ISurlStore> registered = [.. additionalStores ?? [], .. (additionalStoresOverEvents ?? []).Select(build => build(events))];
        if (tlsSrpAccounts is not null)
        {
            registered.Add(new TlsSrpAccountStoreRegistration(
                tlsSrpAccounts,
                tlsSrpSalts ?? CryptographicIdentifierRandom.Instance,
                (change, name) => events.Publish(new StoreChangedEvent(StoreKind.TlsSrpAccounts, change, name, null, null))));
        }

        if (withDirectory)
        {
            var policy = new AuthenticationPolicy(
                new AuthenticationSettings(accountBook, AllowAnonymous: allowAnonymous, AllowPlaintextAuthentication: false, AuthenticationMethods.DefaultAccepted),
                [],
                clock);
            registered.Add(LdapDirectoryStoreRegistration.For(new LdapProtocolServer(policy, policy, clock, events: events)));
        }

        if (withZones)
        {
            registered.Add(DnsZoneStoreRegistration.For(new DnsZoneSet(events: events)));
        }

        if (withKeyspace)
        {
            registered.Add(RedisKeyspaceStoreRegistration.For(new RedisKeyspace(clock, events)));
        }

        return new TestStoreInstance(fileSystem, events, faults, content, mail, bus, accountBook, metadataIndex, registered, proxyAccounts is null ? null : new AccountBook(proxyAccounts));
    }

    /// <summary>
    /// Builds an anonymous-allowing instance holding the one TLS-SRP account <c>--tlsuser</c> and <c>--tlspassword</c> give, whose
    /// accounts added later are salted from <paramref name="randomSeed"/> as <c>--random-seed</c> salts them.
    /// </summary>
    /// <param name="userName">The user name.</param>
    /// <param name="password">The password, hashed as UTF-8.</param>
    /// <param name="randomSeed">The seed later salts are drawn from; the cryptographic source when <see langword="null"/>.</param>
    /// <returns>The instance.</returns>
    public static TestStoreInstance CreateWithTlsSrpAccount(string userName, string password, long? randomSeed = null)
    {
        var salt = new byte[16];
        Array.Fill(salt, (byte)7);
        var group = SrpGroup.Rfc5054Group2048;
        var verifier = Srp6a.ComputeVerifier(group, salt, Encoding.UTF8.GetBytes(userName), Encoding.UTF8.GetBytes(password));
        var accounts = new TlsSrpAccounts(
            [new SrpVerifierEntry(userName, salt, Srp6a.ToUnsignedBigEndian(verifier), group)],
            new byte[TlsSrpAccounts.SimulationSecretLength]);

        return Create(
            allowAnonymous: true,
            tlsSrpAccounts: accounts,
            tlsSrpSalts: randomSeed is { } seed ? new SeededIdentifierRandom(seed).ForServer("tls-srp") : null);
    }

    /// <summary>Releases the instance; an in-memory instance holds nothing to release.</summary>
    /// <returns>A completed task.</returns>
    public ValueTask DisposeAsync() => ValueTask.CompletedTask;
}
