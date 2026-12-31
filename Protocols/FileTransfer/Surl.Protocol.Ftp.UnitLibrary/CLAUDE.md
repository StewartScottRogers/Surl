# Surl.Protocol.Ftp.UnitLibrary

Phase 2. The FTP server, built as
[ADR-0052](../../../Documentation/Planning/Decisions/ADR-0052-how-the-ftp-server-answers-and-the-ftp-data-connection-seam.md)
decides, with
[ADR-0059](../../../Documentation/Planning/Decisions/ADR-0059-how-a-protocol-server-tells-a-limit-from-shutdown.md)
for how it tells a limit from shutdown. Terms (control connection, data connection, passive
and active mode, explicit and implicit FTPS, protection level) are the glossary's, section
"FTP".

**URL schemes answered:** `ftp` and `ftps`; the engine completes `ftps`'s implicit TLS
handshake before `ServeAsync`, so `FtpProtocolServer` claims `ftps` itself.

## What it holds

- `FtpProtocolServer`: the control connection - the greeting, command lines bounded by
  `--max-line` and `--head-timeout` (`FtpLineReader`), and the limit replies of decision 10:
  a limit's cancellation (`ExchangeContext.IsCancelledForALimit`) is answered
  `421 Timeout, closing` after any data connection is closed, and shutdown ends the exchange
  with no farewell (ADR-0059). A limit during a data connection's handshake keeps that `421` on
  the control connection and writes nothing on the data connection. The exception is a limit
  during the handshake after `AUTH TLS` or `AUTH SSL` (ADR-0006 Amendment 8; BL-2283): a cancelled upgrade leaves a
  `StreamConnection` that throws `IOException` on every later read, write, half-close or upgrade,
  so a note is logged and the exchange ends with nothing written after `234`, no `421` and no
  reset. Shutdown during that handshake throws `OperationCanceledException` with no note.
  The head clock (ADR-0006 Amendment 6, BL-2256): the first line has only the time
  `ExchangeContext.GetFirstHeadTimeLeft` gives when the connection is served; every later line
  has a whole head timeout from its first byte; and each TLS handshake the server asks for
  (`TryUpgradeToTlsWithinHeadTimeoutAsync`) has one whole head timeout of its own. Past it the
  handshake after `AUTH TLS` ends the exchange with nothing written after `234` and no reset,
  and a data connection's closes that connection without a reset and answers `425`.
- `FtpCommandResponder`: every command. Logins by `USER`/`PASS` through
  `IAuthenticationPolicy` (decision 3); the current directory and paths through the content
  store (`FtpPath`, decision 2); downloads (`SIZE`, `MDTM`, `REST`, `RETR`, `ABOR`, decision 4);
  listings (`LIST`, `NLST`, `MLSD` over a data connection and `MLST`, only with
  `--list-directories`, in the forms `FtpListingFormat` writes, decision 7; `LIST` alone shows a
  non-zero owner or group ID in decimal in place of `surl`, ADR-0241 decision 2); uploads and file
  management (`STOR`, `APPE`, `MKD`/`XMKD`, `RMD`/`XRMD`, `DELE`, `RNFR`/`RNTO`, only with
  `--allow-uploads`, `550 Not permitted` otherwise, `SITE` included, decision 8).
  `SITE CHMOD <mode> <path>` (ADR-0241 decision 4; mode one to four octal digits) is `200`: a mode without the owner
  write bit marks the file read-only (`ContentStore.MarkFileReadOnly`), any other changes nothing and no mode lifts the
  mark; `550 No such file` for a missing, hidden or forbidden path or a directory losing the bit, `550 Not permitted`
  for a mark in a share the caller may not write, `501` for a bad mode or no path. `SITE CHOWN <uid>[:<gid>] <path>`,
  `CHGRP <gid> <path>`, `UTIME <yyyyMMddHHmm[ss]> <path>` (UTC, 1970 or later) and `HELP` (`FtpCommandResponder.Site.cs`,
  ADR-0241 decision 5) set the content store's own owners and last write times, `200`; a changed owner publishes
  `OwnerChanged`. Every other `SITE` word is
  `504 SITE <word> is not supported`. `STOR` and
  `APPE`, a `REST` before either included, to a file the content store holds read-only are
  `550 Not permitted` before `150`, with no data connection used; one marked after `150` is
  `550 Not permitted` in place of `226`, the data connection closed, not reset; and `DELE` of a
  read-only file is `550 Not permitted`
  ([ADR-0198](../../../Documentation/Planning/Decisions/ADR-0198-a-read-only-file-is-found-by-the-content-store-before-an-upload-and-refused-by-every-protocol.md)
  decision 3). And TLS
  (`AUTH TLS`/`AUTH SSL` only when the server is constructed with `isTlsUpgradeAvailable`,
  `PBSZ`, `PROT C`/`P`, `CCC` always `534`, decision 5).
- Share access (ADR-0102 decisions 2.2 and 2.3, BL-658): `FtpCommandResponder` maps every path
  with `ContentStore.MapRequestPathForCaller`, the caller being the account a checked login
  (`PasswordLoginVerdict.Accepted`) named, or anonymous - before a login and after one
  `--allow-anonymous` accepted unchecked - on the exchange's scheme (`ftp` or `ftps`). A share the
  caller may not read answers as a missing path (`550 No such file` / `550 No such directory`);
  `STOR` or `APPE` in a share it may only read is `550 Not permitted` before any data connection.
- Chosen-error faults (ADR-0124 decision 4, BL-794; `FtpCommandResponder.Faults.cs`): every
  implemented command the login check lets through is asked about at a `Command`-stage
  `FaultPoint` before it runs - its verb, the path it names resolved against the current directory
  (`LIST`/`NLST` without ls options; none for a command naming no path), the account a checked
  login named (none after an unchecked anonymous login), the scheme and the listen URL in the
  engine's form (`ReportedListenUrl.Format`). A matching `error` rule's reply is sent in place of running it,
  so a transfer command opens no data connection and the store is untouched; the log notes it and
  one `FaultAppliedEvent` is published. A `delay` rule holds the command for its `ms` on
`ExchangeContext.TimeProvider` with the idle clock paused, and a `drop` rule aborts the control
connection with no reply and ends the session, both through `CommandStageFaults.FindAndApplyAsync`
(ADR-0141, BL-907). Pinned upstream curl 8.21.0 exits 56 when the control connection closes at
`RETR` or `STOR` (measured by lane 6, 2026-11-11).
- `FtpDataConnections`: one control connection's passive listener or active target
  (`EPSV`, `PASV`, `EPRT`, `PORT`, target parsed by `FtpActiveTargetParser`, decision 6), and
  `ProtectAsync`, which upgrades a data connection to TLS under `PROT P`. Every listener and
  data connection comes from `ExchangeContext.DataConnections` (decision 9). The passive listener's
  peer check and the `PORT`/`EPRT` check use the real peer, `ExchangeContext.TransportRemoteEndPoint`,
  never the client a PROXY protocol header claims (ADR-0239, section 4; BL-3191).
- `DataConnectionUploadStream` and `DataConnectionWriteStream`: the data connection as the
  content store reads an upload and copies a download onto it; an upload's data connection is
  opened at the store's first read, so an upload refused as not permitted never uses one. An
  upload refused as too large (`--max-filesize`, or an `out-of-space` fault rule) has its data
  connection read and discarded until the client half-closes, goes quiet for `RefusedUploadIdleLimit` (10 s) or
  `RefusedUploadDiscardLimit` (60 s) passes in all, then closed, never reset, before the `552`
  (ADR-0052 Amendments 1, 3 and 4; those two constants in `DataConnectionUploadStream.cs` are the
  one place the figures are set); one refused before
  the first read opens it first, with the `150` (and the handshake under `PROT P`), or answers
  `425` when none can be opened. A broken upload (`426`) and a failing file system (`451`)
  still reset it. That `552` is written within `LimitReplyWriteDeadline`
  (`FtpProtocolServer.TryWriteWithinLimitReplyDeadlineAsync`, which the `500` and the two `421`
  replies to a late line and a cancelled exchange use too): written, the control connection stays
  open for the next command; not written in time, the exchange ends and the control connection is
  closed without a reset.
- The server half of upstream curl's test cases (ADR-0080 decision 2, BL-394), never composed by
  the shipped `surl`: `FtpUpstreamTestCaseServer` is `FtpProtocolServer` with the case's
  `FtpUpstreamTestCaseReplies` (parts `data`, `dataNUM`, `size`, `mdtm` and the `<servercmd>`
  lines, read by `FtpUpstreamTestCaseServerCommands`), its control connection wrapped in
  `ReceivedBytesRecordingConnection`. `FtpCommandResponder.UpstreamTestCase.cs` holds the commands
  the case answers in place of the content store (`CWD`, `DELE`, `SIZE`, `MDTM`, `RETR`, `LIST`,
  `NLST`, `STOR`, `APPE`, `RNFR`, `RNTO` - the last two rename nothing and succeed), takes a `USER` with an empty
  name, and dials an `EPRT` or `PORT` target before answering it (`FtpDataConnections.DialsActiveTargetAtOnce`,
  except under a `NODATACONN` word), as upstream's test server does (BL-3197); the shipped server does none of
  these. A `REPLY`'d command is answered with the case's text and not run, and
  no command needs a login first. Below `/fully_simulated` (upstream's wildcard cases; BL-3196) `LIST`, `SIZE` and `RETR` answer from upstream's own made-up tree, not the case (`FtpUpstreamTestCaseSimulatedDirectories`, ported from `tests/directories.pm`); where upstream sends nothing to a `RETR` of no such file, Surl answers `550`. `DELAY`, `SLOWDOWN` and `SLOWDOWNDATA` pace replies and data bytes on `ExchangeContext.TimeProvider` (BL-1134); `NODATACONN425`, `NODATACONN421`, `NODATACONN150`, `PASVBADIP` and `RETRWEIRDO` follow ADR-0156 (BL-1136). `Surl.Conformance.UnitTests` composes it.

## Rules

This library references `Surl.Protocol.Abstractions.UnitLibrary` and `Surl.Content.UnitLibrary`
(one of the horizontal libraries in ADR-0002 decision 3's table, as later ADRs amend it) -
nothing else. Referencing another protocol server is a build break, and
`Surl.Protocol.Abstractions.UnitTests` fails if one appears.

Never construct a `Socket`, `TcpListener`, `UdpClient`, `SslStream` or `HttpListener`
here - not for a data connection either. The control connection comes from the listener seam
and every data connection from `IDataConnectionOpener` in `Surl.Protocol.Abstractions`, so the
tests in the matching `.UnitTests` project drive the server with request bytes measured from
pinned upstream curl through `InMemoryConnection` and `InMemoryDataConnections`, with no
network.

Expected bytes come from a build pinned in `UpstreamCurlBuilds.json`, measured with
`Record-CurlExchange.ps1`, and never from the Curl port (ADR-0003). Pinned upstream curl's
proof against a live `surl` lives in `Surl.Conformance.UnitTests`
(`UpstreamCurlLogsInToSurlOverFtpTests`, `UpstreamCurlFetchesFromSurlOverFtpTests`,
`UpstreamCurlUploadsToSurlOverFtpTests`, the cases of ADR-0052 decision 12).

Peer-made links (ADR-0242 decision 8, BL-3188): `DELE` and `RNFR`/`RNTO` act on the link itself, a dangling one
too, and `RMD` answers a directory link as a missing directory; every other command sees the target.
