# ADR-0207 — One cross-server check proves what a peer may learn (NFR-019)

- **Status:** Accepted
- **Date:** 2026-12-10
- **Decided by:** Claude under Stewart's delegation (root `CLAUDE.md`, "Decisions"), 2026-12-10, in BL-2576. The
  coordinator decided the same day that the check NFR-019 waits on is built; this record decides its design.
- **Builds on:** [ADR-0006](ADR-0006-hardening-for-internet-facing-use.md) section 3 and
  [Amendment 9](ADR-0006-hardening-for-internet-facing-use.md#amendment-9-bl-2145-2026-12-02-which-version-numbers-a-peer-may-be-sent)
  (what a peer may learn, and which versions it may be sent), and the pattern of
  `Application/Surl.Composition.UnitTests/LimitRefusalWriteDeadlineCoverageTests.cs` (NFR-017) and
  `Foundation/Surl.Protocol.Abstractions.UnitTests/ProtocolIsolationTests.cs`.
- **Judged by:** the repository itself. No upstream curl behaviour is involved: the question is what surl sends, not
  what curl does (ADR-0003 is untouched; nothing here cites the Curl port).

## Context

`Documentation/Product/Requirements.md` NFR-019 is `Draft [waits on a check across every server, which does not
exist]`. Its target, from ADR-0006 section 3 and Amendment 9: no local path, exception message or type, stack trace,
operating-system error text or user name in any byte sent to a peer; no version of surl, .NET or the operating system,
except MCP `serverInfo.version` and the protocol-semantics constants of Amendment 9 decision 2's table (NATS `INFO`,
Redis `HELLO`, Azure `x-ms-version`).

Read from source on 2026-12-10: about 60 servers and extended servers write error answers. A bare `.Message` appears
about 260 times under `Protocols/` and `Foundation/` (outside tests), and almost all of them are surl's own error models
(`S3ErrorBody`, `GcsErrorBody`, `OciErrorBody` and the like carry a `Message` of their own). Of the APIs that name a
user, a machine or a version (`Environment.UserName`, `Environment.Version`, `RuntimeInformation`, `OSVersion`),
none is used under `Protocols/` or `Foundation/`; the only uses are in `Application/` (`VersionText`,
`CommandLineRunner`, `SurlMcpHelpText`), which print to the operator, not to a peer. So the claim is true today and
nothing keeps it true.

## Decision

1. **Two layers, one rule that holds for a server added later.** Neither layer lists the servers it trusts.
   - **Layer 1, the source scan** (static, covers every server by construction). `PeerDisclosureSourceScanTests` in
     `Foundation/Surl.Protocol.Abstractions.UnitTests`, beside `ProtocolIsolationTests`, reads every non-test `*.cs` of
     every `*.UnitLibrary` under `Protocols/` and `Foundation/`, found by walking from `Surl.slnx`. It fails on:
     - inside a `catch (T name)` block or exception filter: `name.Message`, `name.ToString()`, `name.StackTrace`,
       `name.GetType()`, `name.Source`, `name.InnerException`, and interpolating or concatenating `name`. A bare
       `.Message` is not scanned: it would flag surl's own error models, and the catch-scoped form flags exactly the
       exception text that must not reach a peer;
     - anywhere: `Environment.UserName`, `Environment.UserDomainName`, `Environment.MachineName`,
       `Environment.Version`, `Environment.OSVersion`, `RuntimeInformation.`, `FileVersionInfo`,
       `AssemblyInformationalVersion`, `GetName().Version` and `GetLastPInvokeErrorMessage`.
     A new library under `Protocols/` or `Foundation/` is read the day it exists, so it needs no registration to be
     held to the rule. Today's scan is expected to find nothing; a hit it finds is fixed, or filed and listed in the
     test's `KnownHits` table with its task (checked to name a task on the board).
   - **Layer 2, the per-scheme disclosure tests** (dynamic, proves the bytes). `PeerDisclosureCoverageTests` in
     `Application/Surl.Composition.UnitTests` holds NFR-017's three tables: `Checked` (a scheme with the test classes
     that prove it), `NothingToSend` (a scheme with no peer, with why: `mcp+stdio` speaks on standard input and
     output) and `KnownGaps` (a scheme with the task that adds its tests). Every scheme of
     `ProtocolServerRegistrations.Original` and `ExtendedProtocolServers.Registrations` must be in exactly one row, so
     **a server registered later has no row and the tests fail until its author gives it one**; a `KnownGaps` row
     must name a task on the board, so a gap cannot be left unowned. A fifth test requires each class named in
     `Checked` to mention `PlantedPeerSecrets`, so a class cannot be named without using the planted values. Each named
     class, `PeerDisclosureTests` in the server's own `.UnitTests` project, plants a Windows path, a POSIX path, a user
     name, an exception message and a version string behind the server's failure paths (a failed login or refused
     command, a missing or unreadable object, an injected store or filesystem exception carrying the planted values, a
     limit refusal), drives them with the server's existing test doubles, and asserts the bytes the peer receives hold
     none of them in raw, UTF-8 or UTF-16 form. `PlantedPeerSecrets` lives in one file,
     `Foundation/Surl.Protocol.Abstractions.UnitTests/PlantedPeerSecrets.cs`, linked into each test project that sets
     `UsesPlantedPeerSecrets` through `Directory.Build.targets` (a link, not a project reference, so test projects stay
     independent).
2. **Amendment 9's allowed versions need no allow-list in either layer.**
   - Layer 1 does not forbid a string that is a constant. The NATS `INFO` version (`NatsInfo.ServedVersion`), the
     Redis `HELLO` version (`RedisConnectionCommands.ReportedVersion`), Azure's `x-ms-version` and the protocol
     versions of decision 2's last row are literals in the source, none read from the build, the runtime or the
     operating system, so none matches a forbidden form. A version a new server read from a build would match
     (`AssemblyInformationalVersion`, `GetName().Version`, `Environment.Version`) and fail.
   - The one number that changes with a build, MCP `serverInfo.version` (Amendment 9 decision 3), is exempt by **exact
     file path and exact symbol** in layer 1: `McpServerIdentity`, and nothing else. A second server cannot join the
     exemption by being an MCP server or by sitting in the same folder; a use in any other file fails. Adding to the
     exemption is an edit to the test, visible in review, and Amendment 9 decision 4 already says only MCP may send
     such a number.
   - Layer 2 treats a version as a planted value: the test plants a version string, so a server that echoes the
     host's version fails, and a server's own constant cannot equal the planted string.
3. **Why both layers.** The scan alone proves a server contains no such call; it cannot see a path that arrives
   inside a message the server did not build (a store exception whose text holds a path, relayed by a general `catch`
   into an error body is caught, but a path in a value read from a store and echoed is not). The disclosure tests alone
   prove only the failure paths their author thought of, and a new server's author can write too few. Together the scan
   closes the API-level doors for every server automatically and the tests prove, per scheme, the bytes.
4. **Out of scope, said so.**
   - **The verbose log is the operator's, not a peer's** (ADR-0006 section 3, last bullet). The scan does not flag a
     use inside a statement that calls a member of an `IExchangeLog`-typed field or parameter declared in the same
     file; nothing else is exempt. NFR-020 governs what the log may hold.
   - **A test's own protocol servers (`SurlServerOptions`) are not surl's code** and are not held to the check; they
     are the test's, and the scan and table read only `Protocols/` and `Foundation/` and the registrations.
   - `Application/` hosts print to the operator and, for `surl-mcp`, to an agent's own client on standard input and
     output; they are not scanned. The MCP `serverInfo.version` exception is the only thing a host sends a peer-like
     reader that changes with a build.
5. **NFR-019 moves from `Draft` to `Enforced by`** the two test classes when every layer is built, in the last task
   below, and not before: the requirement stays `Draft` while any row is in `KnownGaps`.

## Build tasks

All name BL-2576 in `depends-on`; each is one project family with at most two projects of production change and its
own acceptance criteria.

| Task | Builds | Depends on |
| --- | --- | --- |
| BL-2577 | Layer 1: `PeerDisclosureSourceScanTests` | BL-2576 |
| BL-2578 | Layer 2 frame: `PeerDisclosureCoverageTests` with every scheme in `KnownGaps` against its family task, `PlantedPeerSecrets`, the `Directory.Build.targets` link | BL-2576 |
| BL-2579 | HTTP family: http, https, ws, wss, rtsp, HTTP proxy | BL-2576, BL-2578 |
| BL-2580 | File, mail and lookup: ftp, smtp, imap, pop3, dict, gopher, tftp, smb, scp, sftp | BL-2576, BL-2578 |
| BL-2581 | Original messaging, proxy and terminal: ldap, mqtt, socks, telnet | BL-2576, BL-2578 |
| BL-2582 | Extended messaging and Redis: amqp, amqp1, kafka, mqtt5, nats, stomp, xmpp, redis | BL-2576, BL-2578 |
| BL-2583 | Object stores, registry and DNS: s3, az, gs, oci, dns | BL-2576, BL-2578 |
| BL-2585 | Extended HTTP-hosted: grpc, signalr, socketio, mcp, webtransport, coap | BL-2576, BL-2578 |
| BL-2584 | `Requirements.md` NFR-019 to `Enforced by` | BL-2576, BL-2577 to BL-2583, BL-2585 |

## Rejected

- **A coverage table alone.** It proves only what each author wrote and says nothing about a call a test never
  reaches; a forgotten `ex.Message` in a rare path would pass.
- **A dynamic check over every composed server with one shared harness.** The servers differ in framing and in what a
  failure looks like, so one harness would either reimplement each protocol or reach only the ones with a common
  exchange. The per-server tests already own their doubles; the table makes sure each exists.
- **A source scan alone, or a scan for bare `.Message`.** A bare `.Message` flags about 260 error-model uses and would
  need an allow-list of files, which a new server could join silently; the catch-scoped form does not, and scans for
  user name and version APIs are exact. The scan alone cannot see values that reach a peer through data.
- **Exempting the allowed versions by scheme or by an allow-list of servers.** A scheme-keyed exemption lets a new
  server join by being named; constants need no exemption, and the one build-varying number is pinned to a file and a
  symbol.

## Consequences

- A server added to either registration fails `PeerDisclosureCoverageTests` until it has a row, and a new library under
  `Protocols/` or `Foundation/` is read by the scan without being named anywhere.
- Layer 1 can miss exception text relayed through a helper that takes the exception as an argument and formats it;
  layer 2 is the catch for that, and a reviewer adding such a helper adds its tests.
- No production or test code is changed by this record; the tasks above do that work.

## Amendment 1 (BL-2577, 2026-12-10): the operator's log is recognised through `ExchangeContext.Log`

Decided by Claude under Stewart's delegation. Decision 4's exemption named an `IExchangeLog`-typed field or parameter
declared in the same file. Every server reaches the log as `context.Log`, a property of `ExchangeContext` declared in
the abstractions, so no server file declares it and the exemption as written would flag every `context.Log.Note(...)`
(the first scan found about 40 of those). The scan now also collects the capitalised `IExchangeLog`-typed names declared
in `Foundation/Surl.Protocol.Abstractions.UnitLibrary` (today only `Log`) and treats a statement that calls a member
of `.<name>` as the operator's log. Nothing else is exempt. The first scan also found 41 rows (66 uses) of catch-variable
text that are not log calls; they are listed in `KnownHits` against BL-2595 to BL-2599.
## Amendment 2 (BL-2595, 2026-12-10): Foundation rethrows carry fixed text, the cause rides as `InnerException`

Decided by Claude under Stewart's delegation. The `Surl.Networking` and `Surl.Content` rows of `KnownHits` were rethrows
(`new IOException(exception.Message, exception)`, `TlsHandshakeException`, `DataConnectionException`,
`OriginConnectionException`, `TlsClientException`, `ObjectMetadataIndexLoadException`) and one returned string
(`ObjectMetadataIndex`'s `StorageFailure`). The exception types are read by protocol servers, and a server that writes
`exception.Message` to its peer would have sent operating-system text, so every site now throws fixed surl-authored text
and keeps the cause as `InnerException`; `DataConnectionException` and `OriginConnectionException` gained an optional
`innerException` for that. The operator still reaches the detail through the chain. Two sites were type tests, not text
(`exception.InnerException is FileNotFoundException`, `exception.InnerException as IOException`); they moved into small
helpers that take the exception as an argument, which the scan does not read. Tests plant an operating-system message and
check the new message does not contain it. The cost is that the engine's `TLS handshake failed: <message>` note no longer
names, for TLS-SRP, whether the user or the password was wrong; that detail is on the inner `TlsAlertException`.

## Amendment 3 (BL-2601, 2026-12-11): layer 2 names each test class by project

Decided by Claude under Stewart's delegation. Every family lane named its class `PeerDisclosureTests`, one per
`.UnitTests` project, so a `Checked` row that named the class alone passed while any one project still had it. Each row
now lists the `.UnitTests` projects that hold its disclosure tests, and `PeerDisclosureCoverageTests` checks, per
project, that a `PeerDisclosureTests` class is declared there and that its source mentions `PlantedPeerSecrets`. A
further test fails when any `.UnitTests` project declares `PeerDisclosureTests` but is in no row, so a new project cannot
add the class unlisted. A test over a temporary tree pins that a project that lost its class fails while another keeps one.

## Amendment 4 (BL-2602, 2026-12-11): layer 1 reads exception text where it is extracted, and lists each such place

Decided by Claude under Stewart's delegation. BL-2595 to BL-2599 cleared `KnownHits` partly by moving caught text out of
the `catch` block: into a `Reason`, `Fault` or `FilePath` property of an exception class, into a returned or thrown
exception built by a factory (`Because(path, cause)`, `new IOException(failure.Message, failure)`), or into a helper that
takes the exception (`StorageFailureText`, `RefuseAfterFailureAsync`, `SftpWriteFailure`). The catch-scoped rule cannot see
any of those, and the two real leaks the batch found (the AMQP 0-9-1 close text, the MCP tool failure text) were written
that way, so a third would pass too.

Decision: the scan follows the text to **where it is extracted** instead of where it is sent, and every such place is
listed by name.
- A value declared as an exception (parameter, local, field, pattern variable, or the variable of a `{ Failure: { } x }`
  property pattern) is held to the catch rule's uses (`.Message`, `.ToString()`, `.StackTrace`, `.GetType()`, `.Source`,
  `.InnerException`, interpolation, concatenation) anywhere in the file; so is `InnerException.Message`.
- In a file that declares an exception class, a bare read of its own `Message` (`Reason => Message`) and every `string`
  property or field the class declares (`Fault`, `FilePath`, `ReplyText`) is a hit, because a catch can read and relay it.
- A use inside a statement that calls the operator's log stays exempt, as before. A hit reads
  `exception value in <member>`.
- `PeerDisclosureExceptionTextSites` lists each hit's file and member with what it is for (`OperatorOnly`,
  `TypeTestOnly`, `SurlAuthored`, `PeerOwnValue`) and the `.UnitTests` project whose layer-2 `PeerDisclosureTests` plants
  exception text behind the server path that reaches it. A test fails for a hit with no row, a row the scan no longer
  finds, a row listed twice, and a proof project without `PeerDisclosureTests.cs` using `PlantedPeerSecrets`. The 45 rows
  of today were each read; the proof project is the consumer's, checked for existence, not for reaching that member, so
  that pointer's correctness is a review matter.

Why a later server cannot join silently: a row is keyed by file and member, not by server, so a new server's file, and a
new member in a listed file, both fail until someone edits the table in a visible change that must name a proof project. A
second use inside a listed member is not seen; layer 2 is there for that.

Rejected:
- **(a) Following values to a peer-bound writer** (data flow from a caught exception to a writer): needs a semantic model;
  a regex cannot know which call is peer-bound, and base-class-library-only rules out a compiler API.
- **(b) One named type for operator-only text, every site moved onto it**: about 45 sites across 30 libraries, each held to
  100% coverage, for a type the scan would still have to recognise by name and a server could skip by not using it. The
  extraction point is where the scan already works.
- **A per-file or per-library allow-list**: a new server's file could be added wholesale without reading it; per-member
  rows with a proof project make each addition a specific claim.
- **Flagging every member read of a catch variable** (`exception.Code`, `.TimedOut`): about 70 more hits, nearly all
  codes and flags; the text-carrying members are caught at their declaration instead.

## Amendment 5 (BL-2979, 2026-12-23): a failed handshake carries its reason for the operator's log

Decided by Claude under Stewart's delegation. Amendment 2's cost was too high: every failed handshake was logged as
`TLS handshake failed: The TLS handshake failed.`, so an operator could not tell a client with no SRP suite from one
with no certificate (reported by the Surly cookbook's test run). The inner exception that held the detail was never
written anywhere.

1. **Two texts.** `TlsHandshakeException.Message` stays fixed surl-authored text, safe for a server to read.
   `TlsHandshakeException.OperatorReason` says why, and only the operator's log reads it. Every note made from a failed
   handshake writes it: the engine's `TLS handshake failed: <reason>` (implicit TLS and a server's own upgrade), FTP's
   `The TLS handshake on the data connection failed (<reason>); answered 425.` and XMPP's
   `The TLS handshake failed (<reason>); closed.` With nothing more known, the reason is the message.
2. **A refused client certificate is named from surl's own check**, never from the platform's exception text, which
   differs by operating system: `ClientCertificateCheck`, one instance per handshake, keeps
   `The remote certificate was rejected: the client sent none.` or
   `The remote certificate was rejected: the client's certificate is not trusted.` The hand-built TLS 1.3 handshake
   refuses an empty `Certificate` before it asks the check, so there its own `certificate_required` alert gives the
   first. Which certificates are accepted is unchanged.
3. **Any other cause is the innermost exception's message**, platform text included, as v0.1.18 logged it. It may be in
   the operator's log: ADR-0006 section 3 keeps exception text from a peer, not from the operator, and the engine
   already logs a protocol server's exception message. It holds no password, verifier or key. A TLS-SRP login failure
   names the user, as surl's login notes do, so the wrong-password and unknown-user detail Amendment 2 lost is back.
   The log escapes control characters as before.
4. **The scan.** `ServerTlsHandshake`'s `CauseOf` and `TlsHandshakeException`'s `OperatorReason` have rows in
   `PeerDisclosureExceptionTextSites`, proved by the FTP server's `PeerDisclosureTests`, which plants a reason on a
   failed data connection and finds none of it in the bytes sent. The `ServingEngine` row is gone: its note no longer
   reads a declared exception's message outside a log call. `KnownHits` stays empty and no rule changed.

## Amendment 6 (BL-2980, 2026-12-23): a transport failure's cause is written to the operator's log

Decided by Claude under Stewart's delegation. Amendment 2's fixed messages also hid why an accept, a datagram or a
half-close failed. Amendment 5's rule (fixed `Message` for a server, the innermost exception's message for the operator)
now covers them. No new exception type is needed: the cause already rides as `InnerException`, and the engine reads it.

1. **One reader.** `LoggedFailure.Describe` in `Surl.Core` gives an `IOException`'s message followed by
   `Cause: <innermost exception's message>`, when the message does not already hold that text and the cause is not an
   `ObjectDisposedException` (a connection closed on purpose). Its result goes to the log alone; its row in
   `PeerDisclosureExceptionTextSites` says so.
2. **Where it is written.**
   - An accept that fails, which belongs to no exchange:
     `Accepting on <listen URL> failed: <message> Cause: <cause>`. A failed datagram receive loop arrives this way.
   - The recording wrappers note `<message> Cause: <cause>` in the exchange's log when a half-close, or a datagram
     receive, send or move to a new port, throws an `IOException` over a `SocketException`. They note it whether or
     not the server then catches it, so a server's own note that quotes only the fixed message has the reason beside it.
   - The engine's `protocol server threw`, `refusal ... could not be written` and `could not close a connection after
     the cut` notes, which quoted the message alone.
3. **Messages are unchanged.** No server reads anything new, and `KnownHits` stays empty.
