---
id: BL-2622
title: Decide how Surl serves what only the Curl port's client options ask for
priority: Normal
assignee: Claude
pipeline: docs
depends-on: []
touches: [Documentation/Planning/Decisions/ADR-0210-how-surl-serves-what-only-the-curl-ports-client-options-ask-for.md, Documentation/Planning/Decisions/README.md]
requirement: none
created: 2026-12-11
completed: 2026-12-11
---
# BL-2622 — Decide how Surl serves what only the Curl port's client options ask for

## Goal

ADR-0210 sets the rules for every server feature that only a Curl-port client option uses, so the many chains filed from the Surly book's request list share one oracle, one placement rule and one host rule.

## Context

Source: `Z:\repos\Surly\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`, items 1, 4 to 18, 21 and 23 to 25.

The report's repros use these curl options: `--ssh-jump`, `--sse`, `--resumable-upload`, `--webdav-list`, `--webdav-sync`, `--oauth2-client-credentials`, `--dpop`, `--privacy-pass`, `--odoh-proxy`, `--odoh-target`, `--wireguard`, `--grpc-web` and `--otel-endpoint`. Pinned upstream curl 8.21.0 has none of them. Its reference win-x64 build (`UpstreamCurlBuilds.json`, SHA-256 0E773709...8778) was checked by `--help all` on 2026-12-11, and the only related options it lists are `--oauth2-bearer`, `--proxy-http3` (HTTP/3 to an HTTPS proxy, not MASQUE) and `--unix-socket`. They are the Curl port's.

Today's rules:
- ADR-0083 lets the Curl port be a live `Integration` client only for `Surl.Extended.Protocol.*` servers, which answer schemes the port adds.
- Never "as a test client for an original protocol" (root `CLAUDE.md`; ADR-0003).

Most of these features ride original schemes (`http`, `https`, `sftp`, `ws`), so the case is new.

## Acceptance criteria

- [x] `ADR-0210-how-surl-serves-what-only-the-curl-ports-client-options-ask-for.md` is marked "Decided by Claude under Stewart's delegation" and listed in the ADR README.
- [x] Oracle. Such a feature is judged by its specification (the RFC, or gRPC's `doc/PROTOCOL-WEB.md`, or the WHATWG section), and its unit tests replay bytes written from the specification. Where pinned upstream curl 8.21.0 can still drive the exchange with generic options (`-X`, `-H`, `-d`, `--data-binary`, `-u`, `--json`), the bytes it sends are measured with `Record-CurlExchange.ps1`, and an `Integration` test shows it completing. The Curl port is never a client of a feature on an original scheme, and the book's Python stand-ins are never references.
- [x] Placement:
  - A feature of an original server stays in that server, or goes in a horizontal library beside it, added to ADR-0002 decision 3's table.
  - A new kind of listener no curl URL scheme names (the WireGuard peer, the MASQUE proxy) is a `Surl.Extended.Protocol.*` server with an extended listen scheme, off under `SURL_EXTENSIONS=0` (ADR-0083 decision 6).
  - The ADR says whether the Curl port may be such a server's `Integration` client when the traffic it carries is an original scheme.
  - Hand-built primitives (HPKE, Blind RSA, JOSE, BLAKE2s, Noise) each get their own `Cryptography/Surl.Cryptography.<Name>.UnitLibrary`, or `Surl.Jose.UnitLibrary`, built from the BCL only.
- [x] Hosts and stand-in. Every such feature is opt-in (secure by default) and reachable from `surl` (an option with its `--aihelp` facts, topic and example), from `Surl.Api` (a `SurlServerOptions` member) and from `surl-mcp`'s `start_server` (`arguments`, or a field). Each feature ADR states which shared store it uses, what it publishes on the event stream, and how a test seeds, resets, observes and injects faults into it.
- [x] The ADR lists the items of the report it governs, each with its option and its specification.

## Notes

## Log

- 2026-12-11: Created.
- 2026-12-11: Backlog -> Doing.
- 2026-12-11: Doing -> Done. ADR-0210 decides how surl serves features only the Curl port's client options ask for: three kinds, spec oracle, placement, opt-in, SURL_EXTENSIONS scope
