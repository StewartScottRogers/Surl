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
    /// Builds the entry that controls <paramref name="zones"/>; the set itself publishes one
    /// <see cref="StoreChange.Reset"/> or <see cref="StoreChange.Restored"/> per run.
    /// </summary>
    /// <param name="zones">The zones the composed <c>dns</c> server answers from.</param>
    /// <returns>The entry, which also describes the zones' operations.</returns>
    public static ISurlStore For(DnsZoneSet zones) => new DescribedDnsZoneStore(ControlOf(zones), Operations(zones));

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
            (values, _, cancellationToken) => SeedZoneAsync(zones, values.Text("apex")!, values.Text("zone_file_text")!, values.Flag("keep_on_reset"), cancellationToken)),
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

    private static ComposedStoreRegistration ControlOf(DnsZoneSet zones) =>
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
        };

    // The control entry with the operations added, so the shared registration type needs no member only the zones use.
    private sealed class DescribedDnsZoneStore(ISurlStore control, IReadOnlyList<StoreOperation> operations) : ISurlStore
    {
        public StoreName Name => control.Name;

        public IReadOnlyList<StoreName> Dependencies => control.Dependencies;

        public IReadOnlyList<StoreName> LoadsAfter => control.LoadsAfter;

        public IReadOnlyList<StoreAgreement> Agreements => control.Agreements;

        public string? FolderName => control.FolderName;

        public IReadOnlyList<StoreOperation> Operations => operations;

        public Task ResetAsync(CancellationToken cancellationToken) => control.ResetAsync(cancellationToken);

        public Task<StoreSnapshot> TakeSnapshotAsync(long remainingBytes, CancellationToken cancellationToken) =>
            control.TakeSnapshotAsync(remainingBytes, cancellationToken);

        public Task LoadAsync(StoreLoadContext context, CancellationToken cancellationToken) => control.LoadAsync(context, cancellationToken);

        public Task SaveAsync(IStoreFolder folder, CancellationToken cancellationToken) => control.SaveAsync(folder, cancellationToken);
    }
}
