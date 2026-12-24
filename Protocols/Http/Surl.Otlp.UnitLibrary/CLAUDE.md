# Surl.Otlp.UnitLibrary

The OTLP/HTTP receiver's decoders (ADR-0212), kind A under ADR-0210: the OpenTelemetry Protocol specification and
opentelemetry-proto are the oracle; upstream curl and the Curl port play no part in the unit tests.

BL-2642 (traces) and BL-2643 (metrics and logs); the HTTP hosting is BL-2644:

- `OtlpTraceDecoder.DecodeProtobuf` and `DecodeJson` read an `ExportTraceServiceRequest` into `OtlpSpan` records (resource and
  scope attributes flattened onto each span; ids lowercase hex; times Unix nanoseconds as decimal text; `SpanKind` and status
  names; events, links; attributes typed `string`, `int`, `double`, `bool`, `bytes`, `array`, `kvlist`, nested to 64, and
  `none` for an `AnyValue` with nothing set). A malformed body is an `OtlpTraceDecodeResult` carrying a named
  `OtlpMalformed`; no exception leaves the public methods. Unknown fields are skipped in both encodings.
- `OtlpMetricDecoder` and `OtlpLogDecoder` (same two methods, `OtlpMetricDecodeResult` and `OtlpLogDecodeResult`) read `ExportMetricsServiceRequest` into `OtlpMetric` records (gauge and sum value, temporality and monotonic flag; histogram count, sum, min, max, bucket counts and bounds; exponential histogram and summary count and sum only) and `ExportLogsServiceRequest` into `OtlpLogRecord` records (a non-string body as OTLP JSON text). Exemplars, exponential histogram buckets and quantile values are checked and dropped (ADR-0212 amendment 2026-12-11). Metrics and logs have their own field tables (`ProtobufMetricSchemas`, `JsonMetricSchemas`, `ProtobufLogSchemas`, `JsonLogSchemas`) and share everything else.
- `OtlpResponseWriter.WriteEmptyResponse` is zero bytes in protobuf and `{}` in JSON. `OtlpStatusWriter.Write` is the
  `google.rpc.Status` of a failure: code 3 and one fixed message per `OtlpMalformed`, never any input.
- JSON uses `JsonDocument` (no reflection serializer, AOT-safe): lowerCamelCase or the original snake_case names, hex
  `traceId`/`spanId`, 64-bit integers as strings or numbers, enums as integers only (a name is `EnumNotInteger`).
- `ProtobufReader` is this library's own copy of the idea in the gRPC server's reader (not shared, ADR-0212 decision 1): it
  returns `OtlpMalformed` instead of throwing and refuses groups. Messages are field-number tables (`ProtobufTraceSchemas`,
  `JsonTraceSchemas`), so a field is one table row.

`OtlpReceiver` (BL-2644) is the one class the HTTP server calls: `Claims(path)` and `Receive(path, contentType, contentEncoding, body, bodyWasTruncated)` give an `OtlpReply` (200, 400, 413 or 415, the media type and the body). It reads `application/x-protobuf` and `application/json` (parameters and case ignored), `identity` and `gzip` (never more than 16 MiB of output; `InvalidGzip` is a 400, `ExportTooLarge` a 413), decodes with the decoders above and hands each good export to an `IOtlpExportSink` as an `OtlpExport` (path, encoding, decoded byte count, and the `exchangeId` `Receive` was given, null when none) with its records; a rejected export reaches no sink.

References `Surl.Protocol.Abstractions.UnitLibrary` only; never a protocol server. It has no socket and no HTTP types.

BL-2645 adds two public helpers for the `otlp` store in `Surl.Composition.Stores`: `OtlpAttributeJson` (`Of` shows an attribute list, `OfValue` one value, as the OTLP JSON mapping) and `OtlpReplyReason.Of` (the fixed message of a refused reply, so `add_export` refuses with the reason a peer would have been given). The store itself (`OtlpTelemetryStore`, the `IOtlpExportSink`) is not here.
