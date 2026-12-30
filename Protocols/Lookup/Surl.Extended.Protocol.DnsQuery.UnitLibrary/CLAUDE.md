# Surl.Extended.Protocol.DnsQuery.UnitLibrary

An extended server (ADR-0083): it answers the `dns` scheme the Curl port adds, which upstream
curl does not have. ADR-0092 decides how. It is judged by its specifications - RFC 1035, RFC 3596,
RFC 2782, RFC 8659, RFC 3597, RFC 6891 and the transport RFCs ADR-0092 lists - never by the Curl
port's output, and its unit tests replay bytes written by hand from those RFCs.

What is here so far is the message and record codec (BL-479, ADR-0092 decision 2):

- `DnsMessageWriter.Write` writes a `DnsMessage`, compressing names (RFC 1035 section 4.1.4) in
  owners, questions and the RDATA of NS, CNAME, SOA, PTR and MX only; SRV's target and every
  opaque type are never compressed (RFC 2782, RFC 3597 section 4).
- `DnsMessageReader.Read` reads one, and reports what it cannot read as a `DnsReadFault` with the
  header and questions read before it, so a `FORMERR` can echo them. A compression pointer must
  name an offset strictly before the labels it continues, which is how a loop is refused.
- RDATA: `DnsAddressData` (A, AAAA), `DnsDomainNameData` (NS, CNAME, PTR),
  `DnsStartOfAuthorityData`, `DnsMailExchangeData`, `DnsTextData`, `DnsServiceLocationData`,
  `DnsCertificationAuthorityAuthorizationData`, `DnsTlsaData`, `DnsOptData` (read by meaning through
  `DnsOptRecord`) and `DnsOpaqueData` for every other type.

The zones and the authoritative answer (BL-480, ADR-0092 decisions 1 and 2):

- `DnsZoneFolder.LoadAsync` reads every `*.zone` file of a folder through `Surl.Content`'s
  `IContentFileSystem`, in ordinal order, into a `DnsZoneSet`; a fault is a
  `DnsZoneLoadException` naming the file, whose message is the `<reason>` of
  `surl: (37) Could not read <file path>: <reason>`.
- `DnsZoneSet.Add` loads one master file (RFC 1035 section 5) as the zone at its file name
  without `.zone`, bounded by `DefaultMaxZones`, `DefaultMaxRecords` and `DefaultMaxTotalBytes`.
  `DnsMasterFileTokenizer` splits entries, `DnsPresentationReader` reads names, strings, TTLs,
  types and RDATA (or RFC 3597's `\#` form), `DnsZoneFileReader` reads directives and records,
  and `DnsZone` checks what the records must hold together. Each fault is a
  `DnsZoneFileException`: `line <n>: <what>`, or `<what>` alone for the faults no line holds
  (no SOA, a second zone for one apex, a file name that is no apex, the zones' bounds). The
  `<what>` texts are pinned by `DnsZoneSetTests`.
- `DnsZoneSet.Answer` is RFC 1034 section 4.3.2's authoritative lookup (`DnsAuthoritativeLookup`):
  the RRset, ANY, NODATA and NXDOMAIN with the SOA at its negative TTL, CNAME chains through
  every zone (`SERVFAIL` on a loop or past 16), wildcards, referrals with glue, and `REFUSED`.
  `DnsAuthoritativeAnswer.ToResponse` makes the response message: RA = 0, the question echoed.
  AXFR and IXFR questions are not special-cased here; `DnsQueryAnswerer` answers them.

UDP (BL-481, ADR-0092 decisions 2 and 3):

- `DnsQueryAnswerer.Answer` answers one query message whatever carries it, as a `DnsResponse`
  (the message, its OPT kept apart, and the query's OPT), or `null` to drop it: no header or
  QR = 1 is dropped; an opcode other than QUERY is `NOTIMP`, checked before the body; an
  unreadable message, more than one OPT or one not owned by the root is `FORMERR`; QDCOUNT other
  than 1 is `FORMERR` with no question; an OPT version above 0 is `BADVERS`; AXFR and IXFR are
  `REFUSED` unless the answerer was made with `allowZoneTransfer` (then, in a datagram, AXFR is
  `NOTIMP` and IXFR the apex SOA alone); the rest is `DnsZoneSet.Answer`. A response
  carries an OPT (payload 1232, version 0, DO copied) exactly when the query had a readable one.
- `DnsResponseWriter.WriteWithin` writes a response within a limit, cutting additionals, then
  authorities (TC only when they held the negative answer's SOA), then whole answer RRsets with
  TC = 1; the OPT is always kept.
- `DnsUdpResponseWriter.Write` writes it as one datagram within 512 bytes, or the query's OPT
  payload size clamped to 512..1232.
- `DnsUdpProtocolServer` (scheme `dns`, `IDatagramProtocolServer`) answers the flow's first
  datagram and every later one until the engine cancels the exchange.

TCP and zone transfer (BL-482, ADR-0092 decision 4):

- `DnsTcpProtocolServer` (scheme `dns`, `IConnectionProtocolServer`) reads length-prefixed
  queries through `DnsTcpMessageReader`, pipelined or not, and answers each in arrival order on
  the one connection. Once a prefix begins, the message must arrive within the head timeout; a
  length of 0 or past `--max-message`, a dropped message, or the client's close ends the
  connection with no bytes; the engine's idle timeout or maximum duration closes it quietly.
- `DnsTcpResponseWriter.Write` writes the prefix and message as one buffer, cut only past 65535.
- `DnsQueryAnswerer.AnswerOverStream` answers an allowed AXFR or IXFR at a served apex with
  `DnsZoneTransfer.Messages`: the SOA, every other record in zone-file order, the SOA, packed into
  as few frames as fit, the question in the first only; a name that is no apex is `NOTAUTH`.

DNS over HTTPS (BL-483, ADR-0092 decision 5; RFC 8484):

- `DnsOverHttpsHandler` is both `Surl.HttpServing`'s `IHttpRequestHandler` (HTTP/1.1, through
  `Http1ConnectionServer`) and `Surl.Http2`'s `IHttp2StreamHandler` (HTTP/2, through
  `Http2ConnectionServer`); one `AnswerAsync` decides both, and HTTP/2 reads its body through
  `DnsHttp2RequestBody`. Path `/dns-query` only (else `404`); `GET` with one `dns` parameter in
  base64url without padding (`DnsOverHttpsQueryParameter`; else `400`); `POST` of
  `application/dns-message` (else `415`), bounded at 65535 bytes by `DnsOverHttpsQueryBuffer`
  (else `413`; a body that cannot be read whole is `400`); another method `405` with
  `Allow: GET, POST`. A dropped query is `400`; every other is `200` with the DNS response and
  `Cache-Control: max-age` from `DnsOverHttpsCacheLifetime` (the smallest answer TTL, else the
  negative answer's SOA TTL, else 0).
- A query a `drop` fault rule drops (ADR-0141, amendment 1) is answered with `HttpAnswer.DropsExchange`, so nothing of
  it is written: HTTP/1.1 aborts the connection, and on an HTTP/2 stream `ServeStreamAsync` resets that stream with
  `INTERNAL_ERROR` (BL-2280), the connection carrying on.
- A `delay` fault rule's hold ends with the request's token (BL-3097): on an HTTP/2 stream when the client resets it or
  the connection ends, on HTTP/1.1 with the exchange. A login is judged with the exchange's token, so resetting a stream never cuts
  a failed login's refusal delay short (BL-3126).
- The `413`'s write deadline (BL-2263; ADR-0006, section 5 and amendment 7): the answer sets
  `AsksForWriteDeadline`, and on an HTTP/2 stream `ServeStreamAsync` writes it through
  `Http2RequestStream.TryWriteLimitRefusalAsync`; not written within one second on the exchange's clock, it is
  noted in the exchange log and the connection closes without an abort. It has no body, so it waits for no
  flow-control window. No other answer on a stream has a write deadline. On HTTP/1.1 `Surl.HttpServing` bounds
  every refusal.
- `DnsQueryAnswerer.AnswerOverHttp` answers one query; allowed AXFR and IXFR are `NOTIMP` there.
- EDNS(0) padding is answered on DoH and DoQ (`DnsResponseWriter.WritePaddedWithin`, multiples of 468; UDP and TCP never pad).
- The optional login (BL-827; ADR-0092 decision 5): a handler made with an `IHttpAuthenticationSession` (the exchange constructor's
  `authentication`) judges every request to `/dns-query` by it, before the method, as a read: `401` with one
  `WWW-Authenticate` per challenge, or `403`. `DnsConnectionRoutingProtocolServer` starts it from the `dns` policy,
  which challenges a request without credentials only when a login is required to read `dns`: once the scheme has had
  an account, a removal of the last while the server runs included (ADR-0132, amendment 5), or when the
  `--user-ldap` directory serves it. `--allow-anonymous` lets every request through.

DNS over QUIC (BL-484, ADR-0092 decision 5; RFC 9250):

- `DnsOverQuicProtocolServer` (scheme `dns`, `IDatagramProtocolServer`) runs each flow as one QUIC
  connection on `Surl.Quic`'s `QuicDatagramFlowServer`: ALPN `doq` only,
  `initial_max_streams_bidi` 100, `initial_max_streams_uni` 0, no `max_datagram_frame_size`, the
  idle timeout it is given, and the head timeout as the handshake timeout. Cancelled before the
  handshake completes, the flow stops at once; after, `DnsOverQuicConnectionServer` answers it. The exchange's `ShutdownToken` is the flow server's closing-end token (BL-2314, ADR-0196): shutdown never waits out a QUIC closing or draining state, while a limit cancellation still holds it.
- `DnsOverQuicConnectionServer` (`IQuicApplicationProtocol`) serves each client bidirectional
  stream on a task of its own: the two-byte length and the query, answered with
  `DnsQueryAnswerer.AnswerOverStream` (each response length-prefixed, FIN after the last) without
  waiting for the client's FIN. A non-zero Message ID, a unidirectional stream, a length of 0 or
  past `--max-message`, FIN before the message is whole, a dropped message and any byte after the
  query close the connection with `DOQ_PROTOCOL_ERROR` (`DnsOverQuicErrorCode`); a fault of the
  answer `DOQ_INTERNAL_ERROR`. A stream reset (or cut off by the connection ending) before its
  query is whole is dropped. Cancelling the exchange, or the client closing, ends it with
  `DOQ_NO_ERROR`. A stream past the 100 is `Surl.Quic`'s `STREAM_LIMIT_ERROR`.
  A connection `Surl.Quic` closed for a broken QUIC or TLS rule is noted with the rule (BL-3070).
- `DnsOverQuicProtocolServer` is an `IGracefulCutDatagramProtocolServer` (BL-1815, ADR-0188 amendment 6): a flow a
  `close=graceful` drop fault cuts ends with QUIC's `CONNECTION_CLOSE` `NO_ERROR` (type `0x1c`), which `Surl.Quic`
  sends, not a `DOQ_NO_ERROR` application close.
- Tests drive both over `DnsOverQuicTestClient`: pinned upstream curl's recorded HTTP/3 Initials
  (embedded from `Surl.Protocol.Http.UnitTests/Fixtures`), the ALPN list edited to `doq`, `h3-29`.

The chosen-error fault (BL-984; ADR-0124 decisions 4 and 9):

- `DnsQueryFaults.FindErrorAsync` offers each standard query with one question
  (`DnsQueryAnswerer.StandardQueryOf`) to `ExchangeContext.Faults` at `FaultStage.Command` before
  it is answered: `scheme` `dns`, `command` the QTYPE (`A`, `MX`, `TYPE65280`), `path` the QNAME
  in lower case without its trailing dot (`.` for the root). An `Error` rule whose reply is an
  RCODE `1` to `5` answers it with that RCODE alone (`DnsQueryAnswerer.ChosenError`: ID, opcode and
  RD echoed, the question, an OPT when the query had one) and publishes one `FaultAppliedEvent`
  naming the QNAME; another kind or reply is noted and the query answered as usual.
- UDP, TCP and DoQ always ask; DoH asks when its handler is made with the exchange
  (`new DnsOverHttpsHandler(zones, exchange)`), and answers the chosen RCODE as `200`.

The server half of upstream curl's test cases (ADR-0123, BL-570), never composed by the shipped `surl`:
`DnsQueryUpstreamTestCaseReplies` reads a case's `<reply><dns>` lines as upstream's `dnsd` does - one
`A: ` and one `AAAA: ` (a later line replaces an earlier one; `AAAA: ` may be bracketed, as `%HOST6IP`
is `[::1]`); an address not of its family (`none`) gives no record; any other line name throws
`NotSupportedException` with the name as its message - into a root zone (`.zone`, synthesized SOA)
whose wildcard `*` holds the A and AAAA at TTL 2580 and a TXT, so the wildcard node always exists and a
missing type is NODATA, never NXDOMAIN. Its `QueryLog` is `QNAME <name> QTYPE <A|AAAA|HTTPS|<unknown>>`
per query, no trailing dot. `DnsUpstreamTestCaseServer` (`IDatagramProtocolServer`) logs each query,
then answers it with `DnsQueryAnswerer` and `DnsUdpResponseWriter`; no fault plan.

The command line (BL-485, which adds `--allow-zone-transfer`, `--dns-transport` and binds the DoH
and DoQ listeners with TLS and ALPN) builds on it.

This library references `Surl.Cryptography.Hpke.UnitLibrary` (ADR-0222), `Surl.Protocol.Abstractions.UnitLibrary`, `Surl.Content.UnitLibrary`,
`Surl.HttpServing.UnitLibrary`, `Surl.Http2.UnitLibrary` and `Surl.Quic.UnitLibrary`, and may also reference the
horizontal libraries in ADR-0002 decision 3's table as later ADRs amend it - never another
protocol server, original or extended. Never construct a `Socket`, `TcpListener`, `UdpClient`,
`SslStream` or `HttpListener` here; the transport comes from the listener seam.

Reading a zone back (BL-1220; ADR-0164 decision 9): `DnsZoneSet.ExportZone(apex)` returns one zone as master-file text through `DnsZoneFileWriter` - a record a line in zone-file order, absolute names, the TTL, class `IN`, RDATA field by field for A, AAAA, NS, CNAME, PTR, MX, SRV, SOA, TXT, CAA and TLSA (`TLSA <usage> <selector> <matching type> <hex>`, RFC 6698; BL-2754) and as RFC 3597 `\# <length> <hex>` for every other type; bytes below 0x21 or above 0x7E are `\DDD`, and `\ " ; ( ) @ $` (and `.` inside a label) are backslash-escaped. What it writes seeds an identical zone. `null` for an apex no zone has. Publishes nothing. Tests: `DnsZoneSetExportZoneTests`.

Oblivious DoH on the DoH handler (BL-2732; ADR-0222 decision 3; RFC 9230): a `DnsOverHttpsHandler` made with an
`ObliviousDohTarget` (the exchange constructor's `obliviousTarget`; `--odoh-target` composes one, through `Surl.Composition`'s
`ObliviousDohComposition`) serves `GET` and `HEAD` of `/.well-known/odohconfigs` (`ObliviousConfigsPath`, a convention RFC 9230 does not define) as
`200` `application/octet-stream` with no cache field, any other method `405` with `Allow: GET, HEAD`, behind the same login as
`/dns-query`; without the target that path is `404`. A `POST` of `application/oblivious-dns-message` to `/dns-query` is opened
by `ObliviousDohTarget.Open`, answered by the same `DnsQueryAnswerer`, fault plan and zones as any DoH query, and sealed: `200`,
`Cache-Control: no-store`. A body announced or read past `MaxObliviousMessageLength` is `413`; a malformed or wrong-typed message,
bad padding, failed decryption, or a query the answerer drops is `400`; an unknown key id is `401` (before decryption); each a
fixed text. A drop fault drops the exchange as for plain DoH. Each opened, refused or answered query publishes an
`ObliviousDnsEvent` (role `target`; name, type and code only when the query opened; never key, nonce or ciphertext). The code is in
`DnsOverHttpsHandler.Oblivious.cs`; tests are `DnsOverHttpsHandlerObliviousTests`.

Oblivious DoH proxy (BL-2733; ADR-0222 decision 4; RFC 9230 sections 4.1, 4.3, 4.5): a handler made with an `ObliviousDohProxy`
(the exchange constructor's `obliviousProxy`; `--odoh-proxy` composes one, through `ObliviousDohComposition`) serves `/odoh-proxy`
(`ObliviousDohProxy.Path`), behind the same login. Judged in order: not `POST` `405` with `Allow: POST`; not
`application/oblivious-dns-message` `415` (neither carries `Proxy-Status`); `targethost`/`targetpath` missing, repeated, empty or
malformed (`ObliviousDohProxyTarget.TryRead`), an empty body, `400`, a body past `MaxObliviousMessageLength` `413`, each with
`Proxy-Status: surl; error=http_request_error`. `ObliviousDohProxy.RelayAsync` connects through `IOriginTlsConnector` (certificate
verified unless `trustAnyCertificate`; the connector's `AllowedOriginRule` decides reach, `NotAllowed` is `403
http_request_denied`), sends exactly `POST <path>` with `Host`, `Content-Type`, `Accept`, `Content-Length`, `Connection: close` and the
unchanged body, reads the answer (`ObliviousDohTargetReply`: `Content-Length` or close-delimited; chunked, interim or cut-short answers
are unreadable) and returns its status, `Content-Type` and body with `Proxy-Status: surl; received-status=<n>`. Unreachable targets are
`502` (`destination_not_found`, `connection_refused`, `destination_ip_unroutable`, `tls_protocol_error`, `http_response_incomplete`),
a timeout (the connector's, or the injected clock's over the whole relay, 30 s by default) `504 connection_timeout`; bodies are fixed
texts. Each answer past the media-type check publishes an `ObliviousDnsEvent` (role `proxy`; host and path when named; never a name).
Tests: `DnsOverHttpsHandlerObliviousProxyTests`, `ObliviousDohProxyTests`, `ObliviousDohProxyTargetTests`, `ObliviousDohTargetReplyTests`.

Oblivious DoH cryptography (BL-2731; ADR-0222; RFC 9230 sections 5, 6 and 8):

- `ObliviousDohConfigs` writes the one configuration the server offers (`Write`: list length, version `0x0001`, length, KEM `0x0020`,
  KDF `0x0001`, AEAD `0x0001`, public key), and `ComputeKeyId` is `Expand(Extract("", contents), "odoh key id", 32)` over the
  `ObliviousDoHConfigContents`, as RFC 9230 section 6.1 says (ADR-0222 Amendment 1). The response salt is `Q_plain` (the whole
  decrypted plaintext structure, padding included) `|| 0x0010 ||` the 16-byte `resp_nonce`.
- `ObliviousDohMessage` reads (`TryRead`) and writes an `ObliviousDoHMessage`. `ObliviousDohTarget.Open` judges a body in order: no
  message, a short or undecryptable one `OpenFailed`; type not 1 `WrongMessageType`; key id `UnknownKeyId` (before decryption); then
  `BadPadding` and `MalformedDnsMessage`. Named results, never exceptions. `SealResponse` pads the plaintext with zeros to a multiple
  of 468 and derives the key and nonce from `Export("odoh response", 16)` and the query plaintext (section 6.2).
- `IObliviousDohRandom` has `CryptographicObliviousDohRandom` and `SeededObliviousDohRandom` (HMAC-SHA256 counter mode, one stream per
  `ObliviousDohRandomKind`). Tests seal queries with `ObliviousDohTestClient`, written from the RFC's steps with a hand-written HKDF.
