using System.IO.Compression;

namespace Surl.Otlp;

/// <summary>
/// Answers one OTLP/HTTP export: the path, content type, content encoding and body in, the status and body out
/// (ADR-0212 decisions 1 and 3). It has no socket and no HTTP type, so the HTTP server maps both ways and the receiver never
/// learns which HTTP version carried the request. Nothing is held between calls but the sink it was given.
/// </summary>
public sealed class OtlpReceiver
{
    /// <summary>The most a body may hold, compressed or not: 16 MiB.</summary>
    public const int MaxBodyBytes = 16 * 1024 * 1024;

    private const string ProtobufMediaType = "application/x-protobuf";
    private const string JsonMediaType = "application/json";

    private static readonly OtlpReply Unsupported = new(415, null, []);

    private readonly IOtlpExportSink sink;
    private readonly string tracesPath;
    private readonly string metricsPath;
    private readonly string logsPath;

    /// <summary>Creates a receiver.</summary>
    /// <param name="sink">Where each accepted export goes.</param>
    /// <param name="pathPrefix">The prefix before <c>/v1/...</c>: empty, or a path starting with <c>/</c> and not ending in one.</param>
    public OtlpReceiver(IOtlpExportSink sink, string pathPrefix = "")
    {
        ArgumentNullException.ThrowIfNull(sink);
        ArgumentNullException.ThrowIfNull(pathPrefix);
        this.sink = sink;
        tracesPath = pathPrefix + "/v1/traces";
        metricsPath = pathPrefix + "/v1/metrics";
        logsPath = pathPrefix + "/v1/logs";
    }

    /// <summary>Whether <paramref name="path" /> is one of the three paths, exactly (no query, case-sensitive).</summary>
    /// <param name="path">The request path.</param>
    /// <returns><see langword="true" /> when the receiver owns it.</returns>
    public bool Claims(string path) => SignalOf(path) is not null;

    /// <summary>Answers one <c>POST</c> of an export.</summary>
    /// <param name="path">The request path; must be one <see cref="Claims" /> accepts.</param>
    /// <param name="contentType">The <c>Content-Type</c> field, or <see langword="null" /> when none (or more than one) was sent.</param>
    /// <param name="contentEncoding">The <c>Content-Encoding</c> field, or <see langword="null" /> when none (or more than one) was sent.</param>
    /// <param name="body">The body as far as it was kept.</param>
    /// <param name="bodyWasTruncated">Whether the body was longer than the bytes in <paramref name="body" />.</param>
    /// <param name="exchangeId">The exchange of the request that sent the export; <see langword="null"/> when no request did.</param>
    /// <returns>The reply.</returns>
    public OtlpReply Receive(string path, string? contentType, string? contentEncoding, ReadOnlyMemory<byte> body, bool bodyWasTruncated, long? exchangeId = null)
    {
        var signal = SignalOf(path) ?? throw new ArgumentException("The path is not one the receiver owns.", nameof(path));
        var encoding = EncodingOf(contentType);
        var isGzip = IsGzip(contentEncoding);
        if (encoding is null || isGzip is null)
        {
            return Unsupported;
        }

        var failure = bodyWasTruncated || body.Length > MaxBodyBytes ? OtlpMalformed.ExportTooLarge : OtlpMalformed.None;
        if (failure == OtlpMalformed.None && isGzip == true)
        {
            (body, failure) = Decompress(body);
        }

        return failure == OtlpMalformed.None
            ? Decode(signal, new OtlpExport(path, encoding.Value, body.Length, exchangeId), body)
            : Failure(encoding.Value, failure);
    }

    private OtlpSignal? SignalOf(string path) =>
        path == tracesPath ? OtlpSignal.Traces
        : path == metricsPath ? OtlpSignal.Metrics
        : path == logsPath ? OtlpSignal.Logs
        : null;

    // The media type without parameters, compared without case; anything but the two the specification names is no encoding.
    private static OtlpEncoding? EncodingOf(string? contentType)
    {
        var mediaType = contentType?.Split(';', 2)[0].Trim();

        return string.Equals(mediaType, ProtobufMediaType, StringComparison.OrdinalIgnoreCase) ? OtlpEncoding.Protobuf
            : string.Equals(mediaType, JsonMediaType, StringComparison.OrdinalIgnoreCase) ? OtlpEncoding.Json
            : null;
    }

    // None and identity are read as they are, gzip is decompressed; null is any other coding (or a list of them).
    private static bool? IsGzip(string? contentEncoding)
    {
        var coding = contentEncoding?.Trim();
        if (string.IsNullOrEmpty(coding) || string.Equals(coding, "identity", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        return string.Equals(coding, "gzip", StringComparison.OrdinalIgnoreCase) ? true : null;
    }

    // Never more than MaxBodyBytes of output: the read stops the moment one byte past it appears.
    private static (ReadOnlyMemory<byte> Body, OtlpMalformed Failure) Decompress(ReadOnlyMemory<byte> compressed)
    {
        try
        {
            using var input = new MemoryStream(compressed.ToArray());
            using var gzip = new GZipStream(input, CompressionMode.Decompress);
            using var output = new MemoryStream();
            var buffer = new byte[81920];
            int read;
            while ((read = gzip.Read(buffer, 0, buffer.Length)) > 0)
            {
                output.Write(buffer, 0, read);
                if (output.Length > MaxBodyBytes)
                {
                    return (default, OtlpMalformed.ExportTooLarge);
                }
            }

            return (output.ToArray(), OtlpMalformed.None);
        }
        catch (InvalidDataException)
        {
            return (default, OtlpMalformed.InvalidGzip);
        }
    }

    private OtlpReply Decode(OtlpSignal signal, OtlpExport export, ReadOnlyMemory<byte> body)
    {
        var malformed = signal switch
        {
            OtlpSignal.Traces => DecodeTraces(export, body),
            OtlpSignal.Metrics => DecodeMetrics(export, body),
            _ => DecodeLogs(export, body),
        };

        return malformed == OtlpMalformed.None
            ? new OtlpReply(200, MediaTypeOf(export.Encoding), OtlpResponseWriter.WriteEmptyResponse(export.Encoding))
            : Failure(export.Encoding, malformed);
    }

    private OtlpMalformed DecodeTraces(OtlpExport export, ReadOnlyMemory<byte> body)
    {
        var result = export.Encoding == OtlpEncoding.Json ? OtlpTraceDecoder.DecodeJson(body) : OtlpTraceDecoder.DecodeProtobuf(body);
        if (result.IsSuccess)
        {
            sink.AcceptSpans(export, result.Spans);
        }

        return result.Malformed;
    }

    private OtlpMalformed DecodeMetrics(OtlpExport export, ReadOnlyMemory<byte> body)
    {
        var result = export.Encoding == OtlpEncoding.Json ? OtlpMetricDecoder.DecodeJson(body) : OtlpMetricDecoder.DecodeProtobuf(body);
        if (result.IsSuccess)
        {
            sink.AcceptMetrics(export, result.Metrics);
        }

        return result.Malformed;
    }

    private OtlpMalformed DecodeLogs(OtlpExport export, ReadOnlyMemory<byte> body)
    {
        var result = export.Encoding == OtlpEncoding.Json ? OtlpLogDecoder.DecodeJson(body) : OtlpLogDecoder.DecodeProtobuf(body);
        if (result.IsSuccess)
        {
            sink.AcceptLogs(export, result.Logs);
        }

        return result.Malformed;
    }

    // 413 for a size past the bound, 400 for every other failure, both with the Status body in the request's encoding.
    private static OtlpReply Failure(OtlpEncoding encoding, OtlpMalformed malformed) =>
        new(malformed == OtlpMalformed.ExportTooLarge ? 413 : 400, MediaTypeOf(encoding), OtlpStatusWriter.Write(encoding, malformed));

    private static string MediaTypeOf(OtlpEncoding encoding) => encoding == OtlpEncoding.Json ? JsonMediaType : ProtobufMediaType;
}
