# Surl.Otlp.UnitLibrary

The OTLP/HTTP receiver's decoders (ADR-0212), kind A under ADR-0210: the OpenTelemetry Protocol specification and
opentelemetry-proto are the oracle; upstream curl and the Curl port play no part in the unit tests.

BL-2642, traces only (metrics and logs are BL-2643, the HTTP hosting BL-2644):

- `OtlpTraceDecoder.DecodeProtobuf` and `DecodeJson` read an `ExportTraceServiceRequest` into `OtlpSpan` records (resource and
  scope attributes flattened onto each span; ids lowercase hex; times Unix nanoseconds as decimal text; `SpanKind` and status
  names; events, links; attributes typed `string`, `int`, `double`, `bool`, `bytes`, `array`, `kvlist`, nested to 64, and
  `none` for an `AnyValue` with nothing set). A malformed body is an `OtlpTraceDecodeResult` carrying a named
  `OtlpMalformed`; no exception leaves the public methods. Unknown fields are skipped in both encodings.
- `OtlpResponseWriter.WriteEmptyResponse` is zero bytes in protobuf and `{}` in JSON. `OtlpStatusWriter.Write` is the
  `google.rpc.Status` of a failure: code 3 and one fixed message per `OtlpMalformed`, never any input.
- JSON uses `JsonDocument` (no reflection serializer, AOT-safe): lowerCamelCase or the original snake_case names, hex
  `traceId`/`spanId`, 64-bit integers as strings or numbers, enums as integers only (a name is `EnumNotInteger`).
- `ProtobufReader` is this library's own copy of the idea in the gRPC server's reader (not shared, ADR-0212 decision 1): it
  returns `OtlpMalformed` instead of throwing and refuses groups. Messages are field-number tables (`ProtobufTraceSchemas`,
  `JsonTraceSchemas`), so a field is one table row.

References `Surl.Protocol.Abstractions.UnitLibrary` only; never a protocol server. It has no socket and no HTTP types.
