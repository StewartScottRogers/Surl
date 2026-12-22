---
id: BL-2707
title: Carry WireGuard transport data with counters, a replay window and cookie replies
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2706]
touches: [Protocols/Proxy/Surl.Extended.Protocol.WireGuard.UnitLibrary, Protocols/Proxy/Surl.Extended.Protocol.WireGuard.UnitTests, Cryptography/Surl.Cryptography.ChaCha20.UnitLibrary, Cryptography/Surl.Cryptography.ChaCha20.UnitTests]
requirement: none
created: 2026-12-11
completed: 2026-12-11
---
# BL-2707 — Carry WireGuard transport data with counters, a replay window and cookie replies

## Goal

The WireGuard server:
- opens type 4 transport data messages into IP packets, keeping a counter and a sliding replay window;
- seals outgoing packets with padding;
- answers keepalives;
- sends type 3 cookie replies when ADR-0219's load rule says to;
- drops sessions past their key lifetime on the injected clock.

## Context

Source: `Z:\repos\Surly\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`, item 10. ADR-0219 (BL-2703) is the design. BL-2706 built the handshake.

Packets opened are handed to a sink interface; BL-2711 connects it to the user-space IP endpoint. Timers (`REKEY_AFTER_TIME`, `REJECT_AFTER_TIME`, `REJECT_AFTER_MESSAGES`, keepalive) run on the injected `TimeProvider`, never `Thread.Sleep`.

Oracle: specification (ADR-0210): the whitepaper section 5.4.6 (transport data: counter nonce, padding to 16 bytes, keepalive as an empty packet), 5.4.7 (cookie reply: XChaCha20-Poly1305 over the cookie) and 6 (timers and limits). XChaCha20 is built on the hand-built `Surl.Cryptography.ChaCha20` (HChaCha20). If that library lacks HChaCha20, add it there, and add that project to this task's touches before starting.

## Acceptance criteria

- [x] A data message sealed by a test initiator opens to its packet. A replayed counter, a counter older than the window, and a tampered tag are each dropped (tests).
- [x] Outgoing packets are padded to a multiple of 16 and open on the initiator side, and an empty packet is a keepalive (tests).
- [x] Under the load rule, an initiation gets a cookie reply, and a retry carrying the right `mac2` is answered (tests).
- [x] After `REJECT_AFTER_TIME` on the injected clock, a session's data is dropped (a test).
- [x] `dotnet build -warnaserror` is clean, the fast tests pass, and the library stays at 100% line and branch coverage.

## Notes

Done 2026-12-11. HChaCha20 added to Surl.Cryptography.ChaCha20 (draft-irtf-cfrg-xchacha 2.2.1 vector). The peer keeps its own RFC 8439 AEAD (WireGuardAead, pinned by the RFC 8439 2.8.2 and draft XChaCha A.3.1 vectors). Coverage measured with Measure-CodeQuality.ps1: WireGuard 100% line, 100% branch, worst CRAP 6; ChaCha20 100%/100%, worst CRAP 4.

Left for later tasks: the passive keepalive timer (needs the IP endpoint to know when the stack has nothing to send, BL-2711), the drop and delay faults (BL-2711), and efuse-login with mode=cookie (FaultRule has no mode field yet; the load rule is the only cookie trigger now). Outgoing packets are not clamped to the MTU yet (BL-2711).

## Log

- 2026-12-11: Created.
- 2026-12-11: ADR-0219 decided: touches adds Surl.Cryptography.ChaCha20 (HChaCha20); under-load rule, cookie rotation, three sessions and rekeyed/ended events; three criteria added.
- 2026-12-11: Backlog -> Doing.
- 2026-12-11: Transport data, replay window, padding, keepalive, cookie replies, expiry and three-session rule built; HChaCha20 added.
- 2026-12-11: Doing -> Done. WireGuard peer carries transport data: counters, 2^13 replay window, padding, keepalive, cookie replies under load, REJECT_AFTER_TIME expiry, three-session rule; HChaCha20 added
