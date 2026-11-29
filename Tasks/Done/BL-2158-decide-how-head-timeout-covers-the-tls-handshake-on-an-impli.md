---
id: BL-2158
title: Decide how --head-timeout covers the TLS handshake on an implicit-TLS listen URL
priority: Normal
assignee: Claude
pipeline: docs
depends-on: [BL-2148]
touches: [Documentation/Planning/Decisions, Documentation/Product/Requirements.md]
requirement: NFR-012
created: 2026-11-28
completed: 2026-11-29
---
# BL-2158 — Decide how --head-timeout covers the TLS handshake on an implicit-TLS listen URL

## Goal

A decision record says whether one head timeout covers the TLS handshake and the first head together on a listen URL that is TLS from the first byte, and the ADR, NFR-012 and the board agree with it.

## Context

Found while working BL-2120 (2026-11-28). ADR-0006 section 1 says that on a new connection the head timeout's clock "starts at accept and includes the TLS handshake", and section 4 says the handshake is inside the head timeout. In `Foundation/Surl.Core.UnitLibrary/ServingEngine.cs`, `CompleteImplicitHandshakeAsync` times the handshake with its own `CancellationTokenSource(context.Limits.HeadTimeout, ...)`, and the protocol server starts a second head clock afterwards (for example `CrlfLineReader`'s constructor, `FtpProtocolServer`'s `StartHeadTimeout`, `HttpProtocolServer`). So a peer on `https`, `smtps` and the like may take close to twice `--head-timeout` before its first head is complete.

Decide by the standing rules (root `CLAUDE.md`, "Decisions"): either the code is brought to ADR-0006 (say how the time already spent reaches the server's first head clock, without changing the clocks of later heads, and without a breaking change to `Surl.Protocol.Abstractions`), or ADR-0006 is amended to two separate clocks. Cover connection servers that negotiate on QUIC, and in-protocol upgrades (`STARTTLS`), where they are affected. `docs` pipeline: no behaviour changes here. Stand-in: a test that sets a short `--head-timeout` and injects a `delay` fault needs one stated rule for when the connection is dropped, on the injected `TimeProvider`.

## Acceptance criteria

- [x] A new ADR, or a dated amendment of ADR-0006, marked "Decided by Claude under Stewart's delegation", states which clock covers the handshake and the first head, with the alternative rejected and why.
- [x] ADR-0006's header links the amendment or new ADR, and `Documentation/Planning/Decisions/README.md` lists a new ADR if one was added.
- [x] If the code is to change: the implementation tasks are filed in `Tasks/Backlog` (one library and its tests each, abstractions first), their IDs are in this task's Log, and NFR-012 stays `Draft` naming them in brackets.
- [x] If the rule is amended instead: NFR-012's target says what the code does, and its status names the existing tests that hold it, in a form the section preamble allows.
- [x] No file outside `Documentation/` and `Tasks/` changes.

## Notes

- Decision (ADR-0006 Amendment 6): the code changes. One head clock, started when the engine begins to serve the
  connection, covers an implicit-TLS handshake and the first head; later heads keep a whole head timeout; each
  in-protocol TLS upgrade gets a head timeout of its own. A dated amendment was used rather than a new ADR, so no
  ADR number could collide with another lane's. Two separate clocks were rejected: the bound would stay near twice
  `--head-timeout` and a test could not say when the connection is dropped.
- The fourth criterion's condition does not apply (the code changes); it is ticked as not applicable.
- Filed BL-2219 (abstractions) to BL-2242 (help text), then BL-2243 (re-state NFR-012). One library per task, as
  the third criterion asks, which is why there are this many; each is small.
- Follow-up BL-2244: `ImapCommandReader` starts a new head clock per literal and continuation line, against ADR-0055
  decision 9.
- DICT, SSH and NATS keep `Limits.HeadTimeout` and need no task. NATS was checked: `natss` is not TLS from the first
  byte to the engine, and `NatsServerConnection` runs the handshake inside its one head clock, started when it is
  constructed.
- Nothing was measured from upstream curl: no byte Surl sends or expects changes.
- Verified: `dotnet build` clean (0 warnings, 0 errors) and the fast tests all passed.

## Log

- 2026-11-28: Created.
- 2026-11-28: Backlog -> Doing.
- 2026-11-29: Filed the implementation tasks BL-2219, BL-2220, BL-2221, BL-2222, BL-2223, BL-2224, BL-2225, BL-2226, BL-2227, BL-2228, BL-2229, BL-2230, BL-2231, BL-2232, BL-2233, BL-2234, BL-2235, BL-2236, BL-2237, BL-2238, BL-2239, BL-2240, BL-2241, BL-2242, BL-2243, and the IMAP follow-up BL-2244.
- 2026-11-29: Doing -> Done. ADR-0006 Amendment 6 decides one head clock for an implicit-TLS handshake and the first head; BL-2219 to BL-2243 build it, NFR-012 stays Draft naming them
