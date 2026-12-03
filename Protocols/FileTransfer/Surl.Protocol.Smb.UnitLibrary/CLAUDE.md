# Surl.Protocol.Smb.UnitLibrary

Phase 5, built. How the server answers is decided in ADR-0073; what it answers, and what pinned
upstream curl has proven against it, is in `Documentation/Product/Product-Overview.md`, "Built
for Phase 5: LDAP, SMB and RTSP", and its terms are in `Documentation/Wiki/Glossary.md`, section
"LDAP, SMB and RTSP".

The SMB server: SMB version 1 (`NT LM 0.12`, no extended security), the only dialect upstream
curl speaks, over NetBIOS session framing, with curl's NTLMv1 session setup as its login,
serving and receiving files through the content store.

**URL schemes answered:** `smb`, `smbs`

What exists (BL-290, BL-296 to BL-298, ADR-0073 decisions 1 to 8):

- `SmbProtocolServer` - the public `IConnectionProtocolServer`, claiming `smb` and `smbs` itself
  (`smbs` arrives already secured by the engine, so `Surl.Composition`'s
  `ProtocolServerRegistrations.Original` registers it once for both, with no
  `ImplicitTlsSchemeServer`). Takes the `ContentStore`, the `ISmbAuthenticationPolicy` and an
  optional `ISmbChallengeSource` (`SmbSystemChallengeSource`, the operating system's generator,
  when none is given), and runs one `SmbExchange` per connection.
- `SmbExchange` - one connection from its first frame to its close: reads each NetBIOS frame with
  `SmbFrameReader`, has the session answer it, keeps answering every request (curl does not
  notice the server close while it waits), and applies the head timeout, `--max-message` and a
  limit told from shutdown (ADR-0059).
- `SmbSession` - the connection's one session: the negotiate (`SmbNegotiateResponse`), the
  session setup checked through `ISmbAuthenticationPolicy.CheckSmbNtlmV1LoginAsync` (refused
  `ERRSRV/ERRbadpw` and closed), the trees (`MaxTrees`, 16; a share is a top-level directory of
  the content store), the open files (`SmbOpenFile`, `MaxOpenFiles`, 16), reads of at most
  `MaxReadBytes` (61440) and uploads through `ContentStore.OpenUploadAsync` under
  `--allow-uploads`, committed by the close and discarded when the tree or the connection ends.
  Every content store lookup is made through `ContentStore.MapRequestPathForCaller` as the
  session's `ContentCaller` - the account the login accepted, or an anonymous caller for a login
  `--allow-anonymous` accepted unchecked - on the listen URL's scheme (`smb` or `smbs`), so a
  share the caller may not read is `ERRSRV/ERRinvnetname` as a missing one is, and a write it may
  not make is `ERRDOS/ERRnoaccess` (BL-660, ADR-0102 decisions 2.2 and 2.3). An open for writing a
  read-only file is `ERRDOS/ERRnoaccess` with no FID, a file made read-only after the open is
  `ERRnoaccess` at `SMB_COM_CLOSE` with the file unchanged and the connection open, and an open for
  reading succeeds (BL-2330, ADR-0198 decision 3).
- `SmbCommandFaults` - the chosen-error fault (ADR-0135): after the session setup each request asks
  `ExchangeContext.Faults` at the `Command` stage, named `TREE_CONNECT`, `CREATE`, `READ`, `WRITE`,
  `CLOSE` or `TREE_DISCONNECT` with the path `/<share>/<name>`, and a matching `error` rule is answered
  with its NTSTATUS and `SMB_FLAGS2_NT_STATUS` set, publishing `FaultAppliedEvent`. A `delay` rule holds the
  answer on the exchange's clock with the idle clock paused, and a `drop` rule aborts the connection with no
  answer (BL-909, ADR-0135 amendment 1, through `CommandStageFaults`); a reply that does not fit is noted and
  not applied.
- The codec: `SmbRequestDecoder` decodes the eight requests curl sends (`SmbNegotiateRequest`,
  `SmbSessionSetupRequest`, `SmbTreeConnectRequest`, `SmbNtCreateRequest`, `SmbReadRequest`,
  `SmbWriteRequest`, `SmbCloseRequest`, `SmbTreeDisconnectRequest`), reporting a malformed one as
  an `SmbRequestFault`; `SmbResponseEncoder` writes their responses and every refusal
  (`EncodeError`) with a DOS-class `SmbStatus`; `SmbCommand` names the command codes.

What this library does not hold: the NTLMv1 check. The server hands the user, domain, challenge
and responses to `ISmbAuthenticationPolicy` in `Surl.Protocol.Abstractions`; `Surl.Authentication`
implements it with `NtlmV1Calculation` over `Surl.Cryptography`'s hand-built `Des` and `Md4`, and
accepts only when `--auth` names `ntlmv1`. The challenge source is this library's own
`ISmbChallengeSource`, not `Surl.Authentication`'s NTLM one (ADR-0002 decision 3).

**First head clock** (ADR-0006, Amendment 6; BL-2234, BL-2271): a connection's one head is its
negotiate; every read, keep-alives and other frames included (those are still answered), runs on
`ExchangeContext.GetFirstHeadTimeLeft()`. With
`ExchangeContext.FirstHeadClockStartTimestamp` set, that is the head timeout less the time elapsed
since the start (an implicit-TLS handshake included, none once it is all spent); with no start, the
whole head timeout from the start of the read; an infinite head timeout never fires. Past it
nothing is sent and the exchange log notes `SMB connection closed: head timeout`. The clock stops
when a negotiate is read; later messages have no head timeout. A test clock used with the start (`ManualTimeProvider`) overrides
`GetTimestamp` and `TimestampFrequency` so they move with its timers.

`UpstreamCurlTransfersFilesWithSurlOverSmbTests` in `Surl.Conformance.UnitTests` proves the server
against ADR-0030's static-curl Windows build (ADR-0073 decision 11). `Surl.Protocol.Smb.UnitTests`
replays the requests that build sent (`Protocols/FileTransfer/Surl.Protocol.Smb.UnitTests/Fixtures/README.md`).

This library references `Surl.Protocol.Abstractions.UnitLibrary` and `Surl.Content.UnitLibrary`,
one of the horizontal libraries in ADR-0002 decision 3's table, as later ADRs amend it - nothing
else. Referencing another protocol server is a build break, and
`Surl.Protocol.Abstractions.UnitTests` fails if one appears.

Never construct a `Socket`, `TcpListener`, `UdpClient`, `SslStream` or `HttpListener`
here. The server receives its transport from the listener seam in
`Surl.Protocol.Abstractions`, so the tests in the matching `.UnitTests` project can drive
it with request bytes measured from pinned upstream curl, with no network.

Expected bytes come from a build pinned in `UpstreamCurlBuilds.json`, measured with
`Record-CurlExchange.ps1`, and never from the Curl port (ADR-0003).
