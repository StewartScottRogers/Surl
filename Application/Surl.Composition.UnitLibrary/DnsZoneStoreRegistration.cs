using Surl.Extended.Protocol.DnsQuery;
using Surl.Protocol.Abstractions;

namespace Surl.Composition;

/// <summary>
/// Joins the composed DNS zones to whole-instance reset, snapshot and restore (ADR-0158 decisions 4 to 6) and
/// describes their seed, read and list operations as data (ADR-0200 decision 5). Zones loaded from
/// <c>--directory</c> are an in-memory copy of files read once, so reset returns to them and no file is ever
/// written.
/// </summary>
internal static class DnsZoneStoreRegistration
{
    /// <summary>
    /// Describes the operations of <paramref name="zones"/>: <c>add_zone</c> (seed), <c>read_zone</c> and
    /// <c>list_zones</c>.
    /// </summary>
    /// <param name="zones">The zones the operations run against.</param>
    /// <returns>The operations, which behave as the typed members of <see cref="ComposedStores"/> do.</returns>
    public static IReadOnlyList<StoreOperation> Operations(DnsZoneSet zones) =>
    [
        new(
            "add_zone",
            StoreOperationKind.Seed,
            "Adds one zone from zone-file text; a reset drops it unless keep_on_reset is true.",
            [
                new StoreArgument("apex", StoreArgumentType.Text, true, "The zone's apex, a domain name with or without its final dot."),
                new StoreArgument("zone_file_text", StoreArgumentType.Text, true, "The zone file's text."),
                new StoreArgument("keep_on_reset", StoreArgumentType.Flag, false, "Whether a reset returns to a set holding this zone too."),
            ],
            (values, _, cancellationToken) => SeedZoneOrRefuseAsync(zones, values, cancellationToken)),
        new(
            "read_zone",
            StoreOperationKind.Read,
            "Reads one zone back as master-file text.",
            [new StoreArgument("apex", StoreArgumentType.Text, true, "The zone's apex, with or without its final dot.")],
            (values, writer, _) => WriteZone(ReadZone(zones, values.Text("apex")!, ComposedStores.MaxReadBytes), writer)),
        new(
            "list_zones",
            StoreOperationKind.List,
            "Lists the apexes of the zones held, in the order they were added.",
            [],
            (_, writer, _) => WriteApexes(ListZoneApexes(zones), writer)),
    ];

    // A malformed zone, a second zone for an apex and a zone past the bounds are the store's own refusal, in the zone loader's text.
    private static async Task SeedZoneOrRefuseAsync(DnsZoneSet zones, StoreArgumentValues values, CancellationToken cancellationToken)
    {
        try
        {
            await SeedZoneAsync(zones, values.Text("apex")!, values.Text("zone_file_text")!, values.Flag("keep_on_reset"), cancellationToken);
        }
        catch (DnsZoneFileException refusal)
        {
            throw new StoreOperationRefusedException(refusal.Message);
        }
    }

    /// <summary>Adds one zone, as <see cref="ComposedStores.SeedZoneAsync(string, string, bool, CancellationToken)"/> does.</summary>
    /// <param name="zones">The zones, or <see langword="null"/> when no <c>dns</c> listen URL is served.</param>
    /// <param name="apex">The zone's apex.</param>
    /// <param name="zoneFileText">The zone file's text.</param>
    /// <param name="keepOnReset">Whether a reset keeps the zone.</param>
    /// <param name="cancellationToken">Cancels the seed before it starts.</param>
    /// <returns>A task that completes once the zone is added.</returns>
    public static Task SeedZoneAsync(DnsZoneSet? zones, string apex, string zoneFileText, bool keepOnReset, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var held = zones ?? throw new InvalidOperationException("This instance holds no DNS zones.");
        held.SeedZone(apex, zoneFileText, keepOnReset);
        return Task.CompletedTask;
    }

    /// <summary>Lists the apexes, each with its final dot, as <see cref="ComposedStores.ListZoneApexes"/> does.</summary>
    /// <param name="zones">The zones, or <see langword="null"/> when no <c>dns</c> listen URL is served.</param>
    /// <returns>The apexes; none when there are no zones.</returns>
    public static IReadOnlyList<string> ListZoneApexes(DnsZoneSet? zones) =>
        zones is null ? [] : [.. zones.Apexes.Select(apex => apex.ToString())];

    /// <summary>Reads one zone back as master-file text, as <see cref="ComposedStores.ReadZone"/> does.</summary>
    /// <param name="zones">The zones, or <see langword="null"/> when no <c>dns</c> listen URL is served.</param>
    /// <param name="apex">The zone's apex.</param>
    /// <param name="maxBytes">The most bytes of text a read returns.</param>
    /// <returns>The text, or <see cref="ComposedReadOutcome.NotFound"/> or <see cref="ComposedReadOutcome.TooLarge"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="apex"/> is <see langword="null"/>.</exception>
    public static ComposedReadResult<string> ReadZone(DnsZoneSet? zones, string apex, long maxBytes)
    {
        ArgumentNullException.ThrowIfNull(apex);
        var text = zones?.ExportZone(apex);
        if (text is null)
        {
            return ComposedReadResult<string>.Failed(ComposedReadOutcome.NotFound, "No such zone.");
        }

        var byteCount = System.Text.Encoding.UTF8.GetByteCount(text);
        return byteCount > maxBytes
            ? ComposedReadResult<string>.Failed(ComposedReadOutcome.TooLarge, $"The zone holds {byteCount} bytes of text, more than the {maxBytes} a read returns.")
            : ComposedReadResult<string>.Of(text);
    }

    private static Task WriteZone(ComposedReadResult<string> read, IStoreResultWriter writer)
    {
        if (!read.IsFound)
        {
            throw new StoreOperationRefusedException(read.Reason!);
        }

        writer.Text("zone_file_text", read.Value);
        return Task.CompletedTask;
    }

    private static Task WriteApexes(IReadOnlyList<string> apexes, IStoreResultWriter writer)
    {
        writer.BeginList("zones");
        foreach (var apex in apexes)
        {
            writer.BeginItem();
            writer.Text("apex", apex);
            writer.EndItem();
        }

        writer.EndList();
        return Task.CompletedTask;
    }

    /// <summary>Builds the zones as a store that also loads <paramref name="zones"/> from its <c>dns</c> folder.</summary>
    /// <param name="zones">The set the loaded zones are added to.</param>
    /// <returns>The store, behaving as <see cref="For(DnsZoneSet)"/> does and loading from its folder.</returns>
    public static ISurlStore ForFolder(DnsZoneSet zones) => new DnsZoneFolderStore(For(zones), zones);

    /// <summary>
    /// Builds the store that resets, snapshots and restores <paramref name="zones"/>; the set itself publishes one
    /// <see cref="StoreChange.Reset"/> or <see cref="StoreChange.Restored"/> per run.
    /// </summary>
    /// <param name="zones">The zones the composed <c>dns</c> server answers from.</param>
    /// <returns>The store, which also describes the zones' operations.</returns>
    public static DelegateStoreAdapter For(DnsZoneSet zones) =>
        new(
            StoreKind.Zones,
            _ =>
            {
                zones.Reset();
                return Task.CompletedTask;
            },
            (maxBytes, _) =>
            {
                var snapshot = zones.TakeSnapshot(maxBytes);
                return Task.FromResult(new TakenSnapshot(
                    StoreKind.Zones,
                    snapshot.ByteCount,
                    _ =>
                    {
                        zones.Restore(snapshot);
                        return Task.CompletedTask;
                    }));
            })
        {
            LoadsAfter = [StoreName.Content],
            Operations = Operations(zones),
            Subject = zones,
        };
}

/// <summary>
/// The DNS zones as an <see cref="ISurlStore"/> that loads from its <c>dns</c> folder (ADR-0200 decision 2): it
/// behaves as the adapter <see cref="DnsZoneStoreRegistration.For(DnsZoneSet)"/> builds and also reads every
/// <c>*.zone</c> file of the folder into the set once, in ordinal order of their names, and never writes one
/// (ADR-0092 decision 6).
/// </summary>
/// <param name="adapter">The store that resets and snapshots <paramref name="zones"/>.</param>
/// <param name="zones">The set the files' zones are added to.</param>
internal sealed class DnsZoneFolderStore(DelegateStoreAdapter adapter, DnsZoneSet zones) : ISurlStore
{
    /// <summary>The name of the folder under <c>.surl</c> that holds the zone files: <c>dns</c>.</summary>
    public const string ZoneFolderName = StoreFolderNames.Dns;

    /// <inheritdoc />
    public StoreName Name => adapter.Name;

    /// <inheritdoc />
    public IReadOnlyList<StoreName> Dependencies => adapter.Dependencies;

    /// <inheritdoc />
    public IReadOnlyList<StoreName> LoadsAfter => adapter.LoadsAfter;

    /// <inheritdoc />
    public IReadOnlyList<StoreAgreement> Agreements => adapter.Agreements;

    /// <inheritdoc />
    public IReadOnlyList<StoreOperation> Operations => adapter.Operations;

    /// <inheritdoc />
    public string? FolderName => ZoneFolderName;

    /// <inheritdoc />
    public Task ResetAsync(CancellationToken cancellationToken) => adapter.ResetAsync(cancellationToken);

    /// <inheritdoc />
    public Task<StoreSnapshot> TakeSnapshotAsync(long remainingBytes, CancellationToken cancellationToken) =>
        adapter.TakeSnapshotAsync(remainingBytes, cancellationToken);

    /// <inheritdoc />
    /// <exception cref="StoreLoadException">A file cannot be read, or cannot be a zone; the reason is the text of the old <c>(37)</c> message.</exception>
    public async Task LoadAsync(StoreLoadContext context, CancellationToken cancellationToken)
    {
        var folder = context.Folder;
        if (!folder.IsDurable)
        {
            return;
        }

        foreach (var name in await folder.ListAsync(string.Empty, cancellationToken))
        {
            if (name.EndsWith(DnsZoneSet.ZoneFileExtension, StringComparison.OrdinalIgnoreCase))
            {
                await LoadZoneFileAsync(folder, name, cancellationToken);
            }
        }
    }

    /// <inheritdoc />
    public Task SaveAsync(IStoreFolder folder, CancellationToken cancellationToken) => Task.CompletedTask;

    private async Task LoadZoneFileAsync(IStoreFolder folder, string name, CancellationToken cancellationToken)
    {
        try
        {
            await using var stream = await folder.OpenReadAsync(name, cancellationToken);
            if (stream is null)
            {
                return;
            }

            using var bytes = new MemoryStream();
            await stream.CopyToAsync(bytes, cancellationToken);
            zones.Add(name, bytes.ToArray());
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or DnsZoneFileException)
        {
            throw new StoreLoadException(Path.Join(folder.Description, name), exception.Message);
        }
    }
}
