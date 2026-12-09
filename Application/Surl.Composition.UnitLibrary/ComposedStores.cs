using Surl.Authentication;
using Surl.Content;
using Surl.Extended.Protocol.DnsQuery;
using Surl.Extended.Protocol.Redis;
using Surl.MailStore;
using Surl.MessageBus;
using Surl.Protocol.Abstractions;
using Surl.Protocol.Ldap;

namespace Surl.Composition;

/// <summary>
/// The stores of one composed instance, as a test controls them (ADR-0124, decision 3): the content
/// store with its object metadata index, the mail store, the message bus and the account book, plus
/// each further store the instance holds. Seed through the path a protocol writes by;
/// reset, snapshot and restore one store, a chosen set of stores or all of them together.
/// <c>Surl.Api</c>, <c>Surl.Mcp</c> and the loopback control endpoint all drive this surface, so they
/// behave alike; each of the three resets, snapshots and restores every store together.
/// <c>Surl.Api</c> also takes a chosen set; <c>Surl.Mcp</c> and the control endpoint do not yet
/// (ADR-0195, decision 9).
/// </summary>
/// <remarks>
/// <para>
/// Reset and snapshot of the whole instance run over every registered store, one at a time, in the
/// order of <see cref="RegisteredStoreOrder"/>: content, mail, bus and accounts
/// (<see cref="StoreOrder"/>), then, each only when the instance holds it, proxy accounts, TLS-SRP
/// accounts, the Redis keyspace, the LDAP directory, AMQP 0-9-1 exchanges, Kafka producers,
/// sessions, DNS zones and uploads. The Redis keyspace, the LDAP directory and the DNS zones are
/// held only when a listen URL serves them (ADR-0158, Amendment 1). A restore puts back the stores
/// the snapshot holds, in the order they were taken. A chosen set of stores is taken in the same
/// orders and changes only the stores named (ADR-0195, decision 2). The first store that refuses
/// stops the operation with a <see cref="ComposedStoreException"/> naming that store; in a reset or
/// restore the stores before it are already reset or restored. When making the mail owners agree
/// (below) fails, the exception names the mail store, and the store just reset or restored stays so.
/// </para>
/// <para>
/// A reset or restore of exactly one of the mail store and the accounts, named alone, in a set or by
/// a snapshot that holds only one of them, then makes the mail store's owners agree with the account
/// book (ADR-0195, decision 4): an account the book no longer holds has no mail view, one it holds
/// that may log in on a mail scheme, or was configured at start, reaches its mail, and a mailbox that
/// has to be made publishes <see cref="StoreChange.Created"/>. With both, or neither, nothing extra
/// happens.
/// </para>
/// <para>
/// With <c>--directory</c>, the content store, the mail store, the message bus, the AMQP 0-9-1
/// exchanges and the uploads refuse reset, snapshot and restore, so a test fixture never empties a
/// real directory; seeding the first three is ordinary writing and is allowed. A <c>--share</c> on
/// disk makes the content store and the uploads refuse too. Accounts are always in memory and always
/// controllable.
/// </para>
/// <para>
/// Public because more than one host calls it, but not a supported programming interface: it may
/// change in any release (ADR-0099, decision 1).
/// </para>
/// </remarks>
public sealed partial class ComposedStores
{
    /// <summary>
    /// The most bytes a snapshot of this instance's stores may hold together unless a host sets
    /// another bound: 268435456 (256 MiB), ADR-0124 decision 3's <c>MaxSnapshotBytes</c>.
    /// </summary>
    public const long DefaultMaxSnapshotBytes = 268_435_456;

    private readonly ContentStore content;
    private readonly MailboxStore mail;
    private readonly MessageBus.MessageBus bus;
    private readonly AccountBook accounts;
    private readonly LdapProtocolServer? ldapServer;
    private readonly RedisKeyspace? redisKeyspace;
    private readonly DnsZoneSet? dnsZones;
    private readonly List<ISurlStore> controls;
    private readonly AccountBook? proxyAccounts;
    private readonly ISurlEventPublisher events;
    private readonly MailOwnerAgreement mailOwnerAgreement;

    internal ComposedStores(
        ContentStore content,
        ObjectMetadataIndex metadataIndex,
        MailboxStore mail,
        MessageBus.MessageBus bus,
        AccountBook accounts,
        long maxSnapshotBytes = DefaultMaxSnapshotBytes,
        IReadOnlyList<ISurlStore>? additionalRegistrations = null,
        LdapProtocolServer? ldapServer = null,
        RedisKeyspace? redisKeyspace = null,
        DnsZoneSet? dnsZones = null,
        AccountBook? proxyAccounts = null,
        ISurlEventPublisher? events = null)
    {
        this.proxyAccounts = proxyAccounts;
        this.events = events ?? DiscardingSurlEventPublisher.Instance;
        this.redisKeyspace = redisKeyspace;
        this.dnsZones = dnsZones;
        this.content = content;
        MetadataIndex = metadataIndex;
        this.mail = mail;
        this.bus = bus;
        this.accounts = accounts;
        mailOwnerAgreement = new(accounts, mail);
        this.ldapServer = ldapServer;
        MaxSnapshotBytes = maxSnapshotBytes;
        controls =
        [
            ContentRegistration(),
            MailRegistration(),
            BusRegistration(),
            AccountsRegistration(),
            .. ProxyAccountsRegistration(),
            .. additionalRegistrations ?? [],
        ];
    }

    /// <summary>
    /// The four stores every instance holds, in the order they begin <see cref="RegisteredStoreOrder"/>:
    /// content, mail, bus, then accounts (ADR-0124, decision 3). Other stores can follow them, so a
    /// whole-instance reset, snapshot or restore may cover more than these.
    /// </summary>
    public static IReadOnlyList<StoreName> StoreOrder { get; } = [StoreName.Content, StoreName.Mail, StoreName.Bus, StoreName.Accounts];

    /// <summary>
    /// The order a whole instance is reset, snapshotted and restored in: <see cref="StoreOrder"/>, then
    /// any store registered after the four.
    /// </summary>
    public IReadOnlyList<StoreName> RegisteredStoreOrder => [.. controls.Select(control => control.Name)];

    /// <summary>The stores this instance controls, as <see cref="ISurlStore"/>s in <see cref="RegisteredStoreOrder"/>, for the tests.</summary>
    internal IReadOnlyList<ISurlStore> RegisteredStores => controls;

    /// <summary>
    /// The most bytes a snapshot may hold, every store's together; a snapshot past it is refused,
    /// never truncated.
    /// </summary>
    public long MaxSnapshotBytes { get; }

    /// <summary>
    /// The most bytes one item a read returns may hold: 16 MiB, as seeding (ADR-0164, decision 2).
    /// </summary>
    public const long MaxReadBytes = 16_777_216;

    /// <summary>
    /// Returns every registered store to its configured state, one at a time in
    /// <see cref="RegisteredStoreOrder"/>. Each publishes one <see cref="StoreChange.Reset"/>, except
    /// <see cref="StoreKind.Sessions"/> and <see cref="StoreKind.Uploads"/>, which publish one for each
    /// kind of server whose state they hold.
    /// </summary>
    /// <param name="cancellationToken">Cancels a wait for the content store's index lock, or for the uploads of the
    /// S3, Azure Storage or Google Cloud Storage servers.</param>
    /// <returns>A task that completes once every store is reset.</returns>
    /// <exception cref="ComposedStoreException">A store refused, such as one on disk; it names the
    /// store, and the stores before it are reset.</exception>
    public Task ResetAsync(CancellationToken cancellationToken) =>
        ResetStoresAsync(controls, cancellationToken);

    /// <summary>
    /// Returns one store to its configured state, publishing <see cref="StoreChange.Reset"/> as the
    /// whole-instance reset does for that store. A reset of <see cref="StoreKind.Mail"/> or
    /// <see cref="StoreKind.Accounts"/> then makes the mail store's owners agree with the accounts
    /// (ADR-0195, decision 4).
    /// </summary>
    /// <param name="store">The store.</param>
    /// <param name="cancellationToken">Cancels a wait for the content store's index lock, or, for
    /// <see cref="StoreKind.Uploads"/>, for the uploads of the S3, Azure Storage or Google Cloud Storage
    /// servers.</param>
    /// <returns>A task that completes once the store is reset.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="store"/> names no store this instance holds.</exception>
    /// <exception cref="ComposedStoreException">The store refused, such as one on disk.</exception>
    public Task ResetAsync(StoreName store, CancellationToken cancellationToken) =>
        ResetStoresAsync([ControlOf(store)], cancellationToken);

    /// <summary>Returns one built-in store to its configured state, as <see cref="ResetAsync(StoreName, CancellationToken)"/> does.</summary>
    /// <param name="store">The store.</param>
    /// <param name="cancellationToken">Cancels the waits that overload describes.</param>
    /// <returns>A task that completes once the store is reset.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="store"/> names no store this instance holds.</exception>
    public Task ResetAsync(StoreKind store, CancellationToken cancellationToken) =>
        ResetAsync((StoreName)store, cancellationToken);

    /// <summary>
    /// Takes a snapshot of every registered store, in <see cref="RegisteredStoreOrder"/>. Changes
    /// nothing and publishes nothing.
    /// </summary>
    /// <param name="cancellationToken">Cancels the wait for the content store's index lock.</param>
    /// <returns>The snapshot, which only this instance restores.</returns>
    /// <exception cref="ComposedStoreException">A store refused, such as one on disk, or the
    /// snapshot would pass <see cref="MaxSnapshotBytes"/> at that store.</exception>
    public Task<ComposedSnapshot> TakeSnapshotAsync(CancellationToken cancellationToken) =>
        TakeSnapshotOfAsync(controls, cancellationToken);

    /// <summary>
    /// Takes a snapshot of one store. Changes nothing and publishes nothing.
    /// </summary>
    /// <param name="store">The store.</param>
    /// <param name="cancellationToken">Cancels the wait for the content store's index lock.</param>
    /// <returns>The snapshot, holding that store alone, which only this instance restores.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="store"/> names no store this instance holds.</exception>
    /// <exception cref="ComposedStoreException">The store refused, or the snapshot would pass
    /// <see cref="MaxSnapshotBytes"/>.</exception>
    public Task<ComposedSnapshot> TakeSnapshotAsync(StoreName store, CancellationToken cancellationToken) =>
        TakeSnapshotOfAsync([ControlOf(store)], cancellationToken);

    /// <summary>Takes a snapshot of one built-in store, as <see cref="TakeSnapshotAsync(StoreName, CancellationToken)"/> does.</summary>
    /// <param name="store">The store.</param>
    /// <param name="cancellationToken">Cancels the wait that overload describes.</param>
    /// <returns>The snapshot, holding that store alone.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="store"/> names no store this instance holds.</exception>
    public Task<ComposedSnapshot> TakeSnapshotAsync(StoreKind store, CancellationToken cancellationToken) =>
        TakeSnapshotAsync((StoreName)store, cancellationToken);

    /// <summary>
    /// Replaces the contents of each store <paramref name="snapshot"/> holds with the snapshot's,
    /// one at a time in the order they were taken, that of <see cref="RegisteredStoreOrder"/>. Each
    /// publishes one <see cref="StoreChange.Restored"/>, except <see cref="StoreKind.Sessions"/> and
    /// <see cref="StoreKind.Uploads"/>, which publish one for each kind of server whose state they
    /// hold; a restored mail store gives every mailbox a new <c>UIDVALIDITY</c>. A snapshot holding
    /// exactly one of <see cref="StoreKind.Mail"/> and <see cref="StoreKind.Accounts"/> is followed by
    /// making the mail store's owners agree with the accounts (ADR-0195, decision 4).
    /// </summary>
    /// <param name="snapshot">A snapshot this instance took.</param>
    /// <param name="cancellationToken">Cancels a wait for the content store's index lock, or for the uploads of the
    /// S3, Azure Storage or Google Cloud Storage servers.</param>
    /// <returns>A task that completes once every store the snapshot holds is restored.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="snapshot"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="snapshot"/> was taken by another instance.</exception>
    /// <exception cref="ComposedStoreException">A store refused; it names the store, and the stores
    /// before it are restored.</exception>
    public async Task RestoreAsync(ComposedSnapshot snapshot, CancellationToken cancellationToken)
    {
        ThrowIfNotTakenHere(snapshot);
        await RestoreStoresAsync(snapshot.Taken, cancellationToken);
    }

    private static Task Run(Action action)
    {
        action();
        return Task.CompletedTask;
    }

    private static async Task RunNamingTheStoreAsync(StoreName store, string done, Func<Task> operation)
    {
        try
        {
            await operation();
        }
        catch (InvalidOperationException refusal)
        {
            throw new ComposedStoreException(store, done, refusal);
        }
    }

    private ISurlStore ControlOf(StoreName store) =>
        controls.FirstOrDefault(control => control.Name == store)
        ?? throw new ArgumentOutOfRangeException(nameof(store), store.Text, "The store is not one an instance holds.");

    private async Task<ComposedSnapshot> TakeSnapshotOfAsync(IReadOnlyList<ISurlStore> taken, CancellationToken cancellationToken)
    {
        List<TakenSnapshot> snapshots = [];
        long byteCount = 0;
        foreach (var control in taken)
        {
            StoreSnapshot? snapshot = null;
            await RunNamingTheStoreAsync(
                control.Name,
                "snapshotted",
                async () => snapshot = await control.TakeSnapshotAsync(MaxSnapshotBytes - byteCount, cancellationToken));
            byteCount += snapshot!.ByteCount;
            if (byteCount > MaxSnapshotBytes)
            {
                throw new ComposedStoreException(
                    control.Name, $"The snapshot would hold {byteCount} bytes, more than the {MaxSnapshotBytes} it may hold.");
            }

            snapshots.Add(new TakenSnapshot(control.Name, snapshot.ByteCount, snapshot.RestoreAsync));
        }

        return new ComposedSnapshot(this, snapshots);
    }
}
