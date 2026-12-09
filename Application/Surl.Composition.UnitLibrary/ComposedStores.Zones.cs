using Surl.Extended.Protocol.DnsQuery;
using Surl.Protocol.Abstractions;

namespace Surl.Composition;

public sealed partial class ComposedStores
{
    /// <summary>
    /// Adds one zone to the DNS zones as <see cref="DnsZoneSet.SeedZone"/> does: never consults the fault plan;
    /// publishes <see cref="StoreChange.Seeded"/> named for the apex (ADR-0158 decision 3). A reset drops it.
    /// </summary>
    /// <param name="apex">The zone's apex, a domain name with or without its final dot.</param>
    /// <param name="zoneFileText">The zone file's text, at most <see cref="DnsZoneSet.MaxSeedTextBytes"/> bytes.</param>
    /// <param name="cancellationToken">Cancels the seed before it starts.</param>
    /// <returns>A task that completes once the zone is added.</returns>
    /// <exception cref="DnsZoneFileException">The text cannot be a zone, a zone with the apex is held, or the bounds would be passed.</exception>
    /// <exception cref="InvalidOperationException">No <c>dns</c> listen URL is served.</exception>
    public Task SeedZoneAsync(string apex, string zoneFileText, CancellationToken cancellationToken) =>
        SeedZoneAsync(apex, zoneFileText, keepOnReset: false, cancellationToken);

    /// <summary>
    /// Adds one zone to the DNS zones as <see cref="DnsZoneSet.SeedZone"/> does, saying whether a reset of
    /// <see cref="StoreKind.Zones"/> returns to it: never consults the fault plan; publishes
    /// <see cref="StoreChange.Seeded"/> named for the apex (ADR-0158 decisions 3 and 4).
    /// </summary>
    /// <param name="apex">The zone's apex, a domain name with or without its final dot.</param>
    /// <param name="zoneFileText">The zone file's text, at most <see cref="DnsZoneSet.MaxSeedTextBytes"/> bytes.</param>
    /// <param name="keepOnReset">Whether a reset returns to a set holding this zone too, beside the zones loaded
    /// at start; <see langword="false"/> means a reset drops it. No file is written either way.</param>
    /// <param name="cancellationToken">Cancels the seed before it starts.</param>
    /// <returns>A task that completes once the zone is added.</returns>
    /// <exception cref="DnsZoneFileException">The text cannot be a zone, a zone with the apex is held, or the bounds would be passed.</exception>
    /// <exception cref="InvalidOperationException">No <c>dns</c> listen URL is served.</exception>
    public Task SeedZoneAsync(string apex, string zoneFileText, bool keepOnReset, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var zones = dnsZones ?? throw new InvalidOperationException("This instance holds no DNS zones.");
        zones.SeedZone(apex, zoneFileText, keepOnReset);
        return Task.CompletedTask;
    }

    /// <summary>
    /// Lists the apexes of the DNS zones held, in the order they were added, each with its final dot
    /// (<c>example.com.</c>). Publishes nothing and asks no fault rule (ADR-0164, decisions 2, 3 and 9).
    /// </summary>
    /// <returns>The apexes; none when no <c>dns</c> listen URL is served.</returns>
    public IReadOnlyList<string> ListZoneApexes() =>
        dnsZones is null ? [] : [.. dnsZones.Apexes.Select(apex => apex.ToString())];

    /// <summary>
    /// Reads one DNS zone back as master-file text, as <see cref="DnsZoneSet.ExportZone"/> does. Publishes nothing and
    /// asks no fault rule (ADR-0164, decisions 2, 3 and 9).
    /// </summary>
    /// <param name="apex">The zone's apex, with or without its final dot.</param>
    /// <returns><see cref="ComposedReadOutcome.Found"/> with the zone-file text;
    /// <see cref="ComposedReadOutcome.NotFound"/> when no zone has the apex or no <c>dns</c> listen URL is served;
    /// <see cref="ComposedReadOutcome.TooLarge"/> when the text is over <see cref="MaxReadBytes"/> bytes.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="apex"/> is <see langword="null"/>.</exception>
    public ComposedReadResult<string> ReadZone(string apex)
    {
        ArgumentNullException.ThrowIfNull(apex);
        var text = dnsZones?.ExportZone(apex);
        if (text is null)
        {
            return ComposedReadResult<string>.Failed(ComposedReadOutcome.NotFound, "No such zone.");
        }

        var byteCount = System.Text.Encoding.UTF8.GetByteCount(text);
        return byteCount > MaxReadBytes
            ? ComposedReadResult<string>.Failed(ComposedReadOutcome.TooLarge, $"The zone holds {byteCount} bytes of text, more than the {MaxReadBytes} a read returns.")
            : ComposedReadResult<string>.Of(text);
    }
}
