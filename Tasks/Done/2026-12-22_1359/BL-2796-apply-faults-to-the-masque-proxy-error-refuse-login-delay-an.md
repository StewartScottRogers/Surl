---
id: BL-2796
title: Apply faults to the MASQUE proxy: error, refuse-login, delay and drop
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2688]
touches: [Protocols/Proxy/Surl.Extended.Protocol.Masque.UnitLibrary, Protocols/Proxy/Surl.Extended.Protocol.Masque.UnitTests]
requirement: none
created: 2026-12-11
completed: 2026-12-12
---
# BL-2796 — Apply faults to the MASQUE proxy: error, refuse-login, delay and drop

## Goal

The MASQUE proxy honours the fault rules of ADR-0124 with scheme `masque`: `error` and `refuse-login` on the `CONNECT`, `delay` and `drop` on datagrams (and, with `mode=connect`, on the `CONNECT`'s answer).

## Context

Source: `Z:\repos\Surl\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`, item 6. ADR-0216 (BL-2684) is the design. Decision 6 item 4 gives the rules; `ProxyCommandFault` in `Surl.Protocol.HttpProxy` is the model for asking the plan once per `CONNECT`. A rule's `path` matches the `CONNECT`'s path, so a test faults one target.

## Acceptance criteria

- [x] A rule `error` with a status answers the `CONNECT` with that status and opens no UDP flow; `refuse-login` answers `407` (each a test).
- [x] A `drop` rule drops each matching datagram in either direction, with `times=` and `every=`; a `delay` rule delays each on the injected `TimeProvider` (tests with a manual clock).
- [x] With `mode=connect`, `delay` holds the `CONNECT`'s answer and `drop` resets the request stream (tests).
- [x] `dotnet build -warnaserror` is clean, the fast tests pass, and the library stays at 100% line and branch coverage.

## Notes

- The criterion "out-of-space is refused for masque" moved to BL-2868: it belongs to the command-line reader (outside this task's touches), and the rule cannot match anything in the proxy meanwhile (it has no store-write point).
- `every=` is not a fault key; only `times=` exists. `mode=connect` is written `command=CONNECT`; datagram rules are `command=receive` / `command=send` (see the library CLAUDE.md).
- Coverage measured: Surl.Extended.Protocol.Masque.UnitLibrary line 100, branch 100, 156 members, 0 failing, worst CRAP 9.

## Log

- 2026-12-11: Created.
- 2026-12-12: Backlog -> Doing.
- 2026-12-12: Doing -> Done. MASQUE faults: error, refuse-login, delay, drop on CONNECT and datagrams; 100% line and branch; out-of-space refusal filed as BL-2868
