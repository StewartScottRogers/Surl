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
completed:
---
# BL-2796 — Apply faults to the MASQUE proxy: error, refuse-login, delay and drop

## Goal

The MASQUE proxy honours the fault rules of ADR-0124 with scheme `masque`: `error` and `refuse-login` on the `CONNECT`, `delay` and `drop` on datagrams (and, with `mode=connect`, on the `CONNECT`'s answer).

## Context

Source: `Z:\repos\Surl\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`, item 6. ADR-0216 (BL-2684) is the design. Decision 6 item 4 gives the rules; `ProxyCommandFault` in `Surl.Protocol.HttpProxy` is the model for asking the plan once per `CONNECT`. A rule's `path` matches the `CONNECT`'s path, so a test faults one target.

## Acceptance criteria

- [ ] A rule `error` with a status answers the `CONNECT` with that status and opens no UDP flow; `refuse-login` answers `407` (each a test).
- [ ] A `drop` rule drops each matching datagram in either direction, with `times=` and `every=`; a `delay` rule delays each on the injected `TimeProvider` (tests with a manual clock).
- [ ] With `mode=connect`, `delay` holds the `CONNECT`'s answer and `drop` resets the request stream (tests).
- [ ] `out-of-space` is not accepted for `masque` and the existing rule validation says so (a test).
- [ ] `dotnet build -warnaserror` is clean, the fast tests pass, and the library stays at 100% line and branch coverage.

## Notes

## Log

- 2026-12-11: Created.
- 2026-12-12: Backlog -> Doing.
