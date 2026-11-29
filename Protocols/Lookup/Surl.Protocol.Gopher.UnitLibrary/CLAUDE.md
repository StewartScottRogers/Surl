# Surl.Protocol.Gopher.UnitLibrary

Phase 1, alongside HTTP.

The Gopher server (RFC 1436): serves menus and documents from the content store for the
selector upstream curl sends.

**URL schemes answered:** `gopher` and `gophers` (`GopherProtocolServer.Schemes`).
`gophers` is the same server over implicit TLS: the engine performs the handshake and
hands the server a connection that already carries plaintext (ADR-0010), so nothing here
constructs an `SslStream` or calls `UpgradeToTlsAsync`, and a `gophers` exchange is
answered exactly as a `gopher` one, menus included (ADR-0012).

`GopherProtocolServer` answers one selector per connection, as ADR-0012 decides: the
selector is read as a percent-encoded path and mapped by `Surl.Content`'s `ContentStore`,
files are sent byte for byte, directories as RFC 1436 menus, and anything the store
refuses or does not have as one fixed error menu. Share access (ADR-0102 decisions 2.2
and 2.3, BL-662): Gopher has no login, so every selector maps with
`ContentStore.MapRequestPathForCaller` as `ContentCaller.Anonymous` on the exchange's scheme; a
share closed to anonymous, or limited to other schemes, gets the same error menu as a missing
selector. Its fixtures and the commands that
recorded them are in `Protocols/Lookup/Surl.Protocol.Gopher.UnitTests/Fixtures/README.md`.

This library references `Surl.Protocol.Abstractions.UnitLibrary`, and may also reference
the horizontal libraries in ADR-0002 decision 3's table, as later ADRs amend it - nothing
else. Referencing another protocol server is a
build break, and `Surl.Protocol.Abstractions.UnitTests` fails if one appears.

Never construct a `Socket`, `TcpListener`, `UdpClient`, `SslStream` or `HttpListener`
here. The server receives its transport from the listener seam in
`Surl.Protocol.Abstractions`, so the tests in the matching `.UnitTests` project can drive
it with request bytes measured from pinned upstream curl, with no network.

The server half of upstream curl's test cases (ADR-0080 decision 2, BL-396), never composed by
the shipped `surl`: `GopherUpstreamTestCaseServer` reads the selector with `GopherProtocolServer`'s
own reader and answers it with the case's `<data>` from `GopherUpstreamTestCaseReplies`, which
also keeps every byte read (`ReceivedBytesRecordingConnection`). Gopher has no `<servercmd>`.

Expected bytes come from a build pinned in `UpstreamCurlBuilds.json`, measured with
`Record-CurlExchange.ps1`, and never from the Curl port (ADR-0003).

**First head clock** (ADR-0006, Amendment 6; BL-2232): the selector line is a connection's one head, read within
`ExchangeContext.GetFirstHeadTimeLeft()`. With `ExchangeContext.FirstHeadClockStartTimestamp` set, that is the head
timeout less the time elapsed since the start (an implicit-TLS handshake included, none once it is all spent); with no
start, the whole head timeout from the start of the read; an infinite head timeout never fires. Past it the client gets
no bytes: writes are completed, the connection is closed, not reset, and the exchange log notes `HeadTimedOut`. The
clock does not time the answer. `GopherUpstreamTestCaseServer` times its selector line the same way. A test clock used
with the start (`ManualTimeProvider`) overrides `GetTimestamp` and `TimestampFrequency` so they move with its timers.

**Selector faults** (ADR-0138, BL-798; ADR-0141, BL-914): once the selector is read, `GopherProtocolServer` asks
`ExchangeContext.Faults` through `GopherSelectorFaults` at the `Command` stage with the request path
(`/a`); a matching `error` rule is answered with the error menu `3<reply>\t\terror.host\t1` before the
content store is asked, publishing `FaultAppliedEvent`. A `delay` rule holds the answer for its `ms` on
`ExchangeContext.TimeProvider` with the idle clock paused (the hold ends early if the client closes or resets the
connection), and a `drop` rule aborts the connection with nothing written, each through
`CommandStageFaults.FindAndApplyAsync` with one `FaultAppliedEvent` (ADR-0141, BL-914). Only an `error` rule whose reply
does not fit, or a rule of a kind other than `error`, `delay` or `drop`, is noted and not applied.
