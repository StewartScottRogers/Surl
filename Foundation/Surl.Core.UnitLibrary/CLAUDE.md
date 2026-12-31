# Surl.Core.UnitLibrary

The serving engine: starts a listener for each listen URL, hands each accepted connection
or datagram flow to the protocol server its scheme names, enforces connection limits and
timeouts, and shuts down cleanly. Time comes from an injected `TimeProvider`; transports
come from `Surl.Networking` through the seams in `Surl.Protocol.Abstractions`.

A stop waits the shutdown grace period (`--shutdown-grace`, ADR-0237; 5 s by default, zero allowed) for open
exchanges, cancels them, and after the same period again ends the lingering close of each connection still
closing (`IConnection.EndLingeringCloseWhenCancelled`), data connections included.

It also holds the instance's event stream (`SurlEventStream`) and fault plan (`FaultPlan`,
ADR-0124 decision 4). The engine applies only `Accept`-stage `Delay` and `Drop` rules itself
(before any byte and before an implicit TLS handshake, publishing `FaultAppliedEvent`);
login, store and command faults are found in the same plan through `ExchangeContext.Faults`
and applied by the code that owns that stage. Each exchange's `ExchangeDeadlines` is its
`ExchangeContext.IdleClock`, so a server holding a command-stage delay pauses the idle timeout
(ADR-0141).

The first head clock (ADR-0006, Amendment 6; BL-2246): every connection exchange handed to a server carries
`ExchangeContext.FirstHeadClockStartTimestamp`, the engine's `TimeProvider.GetTimestamp()` read after any
`Accept`-stage delay and before an implicit TLS handshake, so a server that times its first head with
`GetFirstHeadTimeLeft()` has the head timeout less the handshake's time. Not every server does yet, and the
amendment's decision 5 lists what times its first head otherwise. The handshake keeps a head-timeout
clock of its own, started at the same moment. A datagram exchange carries no start. The tests'
`ManualTimeProvider` overrides `GetTimestamp` and `TimestampFrequency` so elapsed time moves with its timers.

`FaultPlan.AddOverride(FaultOverrideScope, FaultOverride)` (BL-811, ADR-0124 decision 5) puts a
`Surl.Api` response override in the plan's order under the next `f<n>`. While the plan holds no
override `FindAsync` completes synchronously under the lock as before; with one, it snapshots the
entries, asks each matching override outside the lock (an entry removed meanwhile is skipped), and
returns the answer under the override's ID, or goes on to the next entry when it answers null. The
plan does not bound or catch the decision: `Surl.Api`'s `ResponseOverrideHook` does. `Rules` lists
rules only. `FaultPlan.StageOf` is public so the override can check its answer's stage.

This library references `Surl.Protocol.Abstractions.UnitLibrary` and no protocol server.
Protocol servers receive what it provides through the contracts in Abstractions.

`EventPublishingDecryptedBytesSink` (ADR-0169; ADR-0182, amendments 1, 21, 22 and 37) notes the decrypted bytes a server
reports and publishes them raw. When the server redacts and its redactor is an `IStreamReceivedBytesRedactor`, one
instance per exchange takes every received `Decrypted` chunk of a stream, under a lock. Received `Decoded` text goes to a
fresh redactor's `RedactDecodedText` when it is an `IDecodedTextReceivedBytesRedactor`. Received `Decrypted` bytes with
no stream ID and every frame payload (`ReceivedFramePayload`) go to a fresh redactor's `RedactStreamlessBytes` or
`RedactFramePayload` when it is an `IStreamlessAndFramePayloadReceivedBytesRedactor`. Every other received chunk or
frame payload goes through a fresh redactor flushed at the chunk's end.
`Surl.Core.UnitTests` references `Surl.Http3` to prove with the real redactor that a split `HEADERS` frame and a secret
field of decoded header text are withheld, and that a datagram or `DATA` payload shaped like a secret `HEADERS` frame is
noted as received.

The identifier sources (ADR-0124, decision 6; BL-851): `CryptographicIdentifierRandom.Instance`
(stateless, `RandomNumberGenerator`) and `SeededIdentifierRandom(seed)`, whose `ForExchange(exchangeId)`
and `ForServer(name)` each return a fresh `IIdentifierRandom` - SHA-256 in counter mode
(`Sha256CounterIdentifierRandom`) over a label, the seed and the exchange ID or name - so one
exchange's identifiers never depend on what other exchanges drew. Non-secret identifiers only.

`ExchangeTlsLoginJudge` (ADR-0165, BL-1224) is the `ITlsLoginJudge` the engine gives each accepted
connection (`UseTlsLoginJudge`, once its `ExchangeContext` exists, so implicit TLS and STARTTLS alike).
`ShouldRefuseAsync` asks the fault plan at `FaultStage.Login` (exchange, listener, scheme, account) and, for a
`RefuseLogin` rule only, publishes `FaultAppliedEvent`; `Judged` then publishes `LoginJudgedEvent` with mechanism
`tls-srp` and `IsRefusedByFault` set when that refusal came first. No secret is in either event.

A `Drop` rule with `after-bytes` counts every byte the exchange sends on all its connections (ADR-0124
amendment, BL-1518/BL-1519): `ExchangeDropBudget` is one lock-guarded count shared by the control
connection and every data connection (`ExchangeDataConnections.DropBudget`), each wrapped in a
`DroppingAfterBytesConnection`. The write that reaches the count is cut at it, then every joined
connection is aborted and the note and one `FaultAppliedEvent` are written once. With `FaultRule.Close = Graceful`
(ADR-0188, BL-1613) each joined connection is instead disposed (lingering close, ADR-0021), last joined first so data goes
before control, no `Abort`, and the note reads `Exchange <id> cut after <N> bytes sent by fault rule <rule id>, closing
gracefully.`; a close that throws (a peer already gone) is caught per connection, so the others still close and the
event is still published (BL-2949), and it is noted as `Exchange <id> could not close a connection after the cut by
fault rule <rule id>: <exception type>: <message>`; a datagram flow ignores `Close` and behaves as a drop, except for an `IGracefulCutDatagramProtocolServer`
on a listen URL it answers `ClosesCutFlowsGracefully` for (HTTP/3, DNS over QUIC, WebTransport; ADR-0188 amendments 5
and 6, BL-1801, BL-1815): its flow is a `GracefullyCutAfterBytesDatagramFlow` (whole datagrams counted as
`SilencedAfterBytesDatagramFlow` does, closing datagrams sent uncounted), the server closes its connection at the cut,
and the note is the graceful one. The `FaultAppliedEvent` of every `Accept`-stage drop carries `Close` (BL-1794), how the
engine ended it rather than what the rule asked: `Graceful` for either graceful cut, `Reset` for the reset cut, a drop
before any byte and every other datagram drop; a `Delay`'s event carries none.

An `Accept`-stage `Delay` hold ends when the client leaves (ADR-0141, amendment 2; BL-1521): the engine
races the delay against `IConnection.WatchForPeerCloseAsync` (64 KiB read-ahead, bytes kept for a client that
stays). A half-close or reset ends the exchange unserved with the note `Exchange <id>: the client
closed|reset the connection during the hold by fault rule <rule id>.`, aborts the connection after a reset,
and frees the `--max-connections` slots in `RunExchangeAsync`'s `finally`; the idle clock is restarted either
way. `IdleClockRestartingConnection` (without restarting the idle clock), `RecordingConnection` and
`DroppingAfterBytesConnection` forward the watch. A datagram flow has no peer to watch and is held in full.
The hold ends only once its watch has finished, so neither an implicit TLS handshake nor the server's first
read overlaps a cancelled watch. Whichever of the delay and the watch ends first decides: a half-close or reset
the watch reports only after the delay ran out is ignored, and the handshake or the first read meets it
(ADR-0141, amendment 5; BL-2269). An `IConnection` whose watch ignores its token would hold the exchange open,
shutdown included.

Each connection listener the engine starts is handed a report through `IConnectionListener.ReportRefusedPeersTo` (ADR-0218 amendment 1; BL-2865): a listener that closes a peer unanswered (the VM socket listener, for the wrong VM or an unreadable peer) calls it, and the engine publishes a `PeerRefusedEvent` and notes it outside any exchange. Connection-limit refusals stay a note only.

Sent bytes are redacted too when the server's redactor is an `ISentBytesRedactor` (`RedactingExchangeLog.BytesSent`) or, for a stream's `Decrypted` bytes and `SentFramePayload` pieces, an `IStreamSentBytesRedactor` (`EventPublishingDecryptedBytesSink`, through the one stream redactor); events stay raw (ADR-0182, amendment 38; BL-2787).

A transport failure's message is fixed text, so the log also says why (ADR-0207, amendment 6): `LoggedFailure.Describe` adds `Cause: <innermost message>` to an `IOException`'s message, the engine notes a failed accept outside any exchange, and `RecordingConnection` (half-close) and `RecordingDatagramFlow` (receive, send, move) note a failure over a `SocketException` before rethrowing it.

`ProxyProtocolHeaderReader` (ADR-0239; BL-3120) reads a PROXY protocol header, version 1 or 2, from an
`IConnection` and no byte after it. A bad header is a `ProxyProtocolHeaderReading` with a refusal reason, never an
exception; a cancelled or failed read throws, so the caller times the header.

With `ServingEngine.ReadsProxyProtocolHeader` set (off by default; BL-3121), each accepted connection has its header read
before the exchange opens, TLS and the server (`ServingEngine.ProxyProtocol.cs`), and is then wrapped in a
`ProxyProtocolConnection`, whose `RemoteEndPoint` is the claimed client; `ExchangeStartedEvent.TransportClient` keeps the
real peer, which connection limits and refusals use. A missing, malformed or late (head timeout) header, a reset
included, aborts the connection and publishes `PeerRefusedEvent`. The idle timeout, `--max-time` and shutdown close it
gracefully with a note and no event.

With the setting on, a passive data connection begins with a header too (`ExchangePassiveDataListener`; BL-3191),
read before data TLS on one clock with its accept and noted; its claim is used for nothing. A missing, malformed or
late one aborts the connection and fails the accept with a `DataConnectionException`, which FTP answers `425`. An
active data connection has none. `ExchangeContext.TransportRemoteEndPoint` is the real peer, which FTP's
data-connection checks use.
