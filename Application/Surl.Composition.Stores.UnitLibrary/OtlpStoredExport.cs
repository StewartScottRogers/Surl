using Surl.Otlp;

namespace Surl.Composition.Stores;

/// <summary>What the <c>otlp</c> store knows of one accepted export besides its records (ADR-0212 decision 5).</summary>
/// <param name="Sequence">The export's number, from 1, shared by the three signals.</param>
/// <param name="Signal">The signal the export carried.</param>
/// <param name="Received">The instant the export was received, from the injected clock.</param>
/// <param name="Encoding">The encoding the request used.</param>
/// <param name="Path">The request path.</param>
/// <param name="RecordCount">How many spans, metrics or log records the export held.</param>
/// <param name="ByteCount">The size of the decoded request body.</param>
/// <param name="ResourceAttributes">The attributes of the export's first resource; none for an empty export.</param>
public sealed record OtlpStoredExport(
    long Sequence,
    OtlpSignal Signal,
    DateTimeOffset Received,
    OtlpEncoding Encoding,
    string Path,
    int RecordCount,
    int ByteCount,
    IReadOnlyList<OtlpAttribute> ResourceAttributes);

/// <summary>One record the <c>otlp</c> store keeps with the export it arrived in.</summary>
/// <typeparam name="T">The record type: span, metric or log record.</typeparam>
/// <param name="Export">The export the record arrived in.</param>
/// <param name="Record">The record.</param>
public sealed record OtlpStoredRecord<T>(OtlpStoredExport Export, T Record);
