using Surl.Authentication;
using Surl.Content;
using Surl.Core;
using Surl.Extended.Protocol.DnsQuery;
using Surl.Extended.Protocol.Redis;
using Surl.MailStore;
using Surl.Protocol.Abstractions;
using Surl.Protocol.Ldap;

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
        IReadOnlyList<ISurlStore> additionalStores)
    {
        Files = files;
        Events = events;
        Faults = faults;
        Content = content;
        Mail = mail;
        Bus = bus;
        Accounts = accounts;
        MetadataIndex = metadataIndex;
        Stores = TestComposedStores.Create(
            content, metadataIndex, mail, bus, accounts, additionalRegistrations: additionalStores);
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
        long maxUploadBytes = 0)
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
        List<ISurlStore> registered = [.. additionalStores ?? []];
        if (withDirectory)
        {
            var policy = new AuthenticationPolicy(
                new AuthenticationSettings(accountBook, AllowAnonymous: allowAnonymous, AllowPlaintextAuthentication: false, AuthenticationMethods.DefaultAccepted),
                [],
                clock);
            registered.Add(LdapDirectoryStoreRegistration.For(new LdapProtocolServer(policy, policy, clock)));
        }

        if (withZones)
        {
            registered.Add(DnsZoneStoreRegistration.For(new DnsZoneSet(events: events)));
        }

        if (withKeyspace)
        {
            registered.Add(RedisKeyspaceStoreRegistration.For(new RedisKeyspace(clock, events)));
        }

        return new TestStoreInstance(fileSystem, events, faults, content, mail, bus, accountBook, metadataIndex, registered);
    }

    /// <summary>Releases the instance; an in-memory instance holds nothing to release.</summary>
    /// <returns>A completed task.</returns>
    public ValueTask DisposeAsync() => ValueTask.CompletedTask;
}
