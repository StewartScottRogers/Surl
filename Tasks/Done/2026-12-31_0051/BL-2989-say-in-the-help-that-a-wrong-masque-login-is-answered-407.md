---
id: BL-2989
title: Say in the help that a wrong MASQUE login is answered 407
priority: Low
assignee: Claude
pipeline: direct
depends-on: []
touches: [Application/Surl.Cli.Help.UnitLibrary/AiHelpProse/AiHelpProse.Masque.cs, Protocols/Proxy/Surl.Extended.Protocol.Masque.UnitLibrary, Protocols/Proxy/Surl.Extended.Protocol.Masque.UnitTests, Application/Surl.Cli.Help.UnitLibrary/ManualText/ManualText.ProxyOptions.cs, Application/Surl.Cli.Help.UnitTests, Foundation/Surl.Networking.UnitTests/TlsApplicationProtocolsTests.cs, Documentation/Planning/Decisions/ADR-0216-the-masque-proxy.md]
requirement: none
created: 2026-12-24
completed: 2026-12-24
---
# BL-2989 — Say in the help that a wrong MASQUE login is answered 407

## Goal

The help and the server agree on what a wrong MASQUE proxy login gets.

## Context

Surly's report 3 (https://github.com/StewartScottRogers/Surly/blob/master/Documentation/Bug-Reports/2026-12-24T0844-Surl-bug-report.md). Reproduced on preview.32 on 2026-12-24 over the HTTP/1.1 upgrade: a wrong password gets 407 and the right one 101, while `surl --aihelp masque` says a wrong one gets 403. RFC 9110 section 15.5.8 and surl's other HTTP proxy point to 407, so the help is expected to change; check the ADR and the HTTP/2 and HTTP/3 forms first.

## Acceptance criteria

- [x] Tests pin what a wrong login gets over HTTP/1.1, HTTP/2 and HTTP/3.
- [x] The help, the manual and the ADR say the same as the tests.
- [x] New and changed code has 100% line and branch coverage, measured before this box is ticked.

## Notes

- The server needed no change. Under surl's own policy a wrong password is answered 407 with a `proxy-authenticate`
  challenge over HTTP/3 and over the HTTP/1.1 Upgrade, as a missing login is. Both are now pinned with the real policy.
- The 403 in the help came from the tests' scripted policy, which answered other credentials `Forbidden`; surl's own
  session challenges them. The fake now does the same and keeps one named value that is forbidden.
- `Forbidden` (403) is left for a request no challenge can be offered to; ADR-0216 decision 3 now says so.
- There is no HTTP/2 form: the masque TCP port offers no ALPN protocol (pinned in `TlsApplicationProtocolsTests`), and an
  HTTP/2 preface sent anyway is answered `HTTP/1.1 400 Bad Request` with no login judged (pinned). So box 1's "HTTP/2"
  is met by pinning that there is none.
- The manual had no MASQUE text; `PROXY OPTIONS` now has three lines.
- Measured 2026-12-24 with `Measure-CodeQuality.ps1 -Library`: Surl.Cli.Help and Surl.Extended.Protocol.Masque
  UnitLibrary each 100% line and 100% branch, 0 failing members.
- Whole fast suite: 40562 passed, 0 failed, 12 skipped; format and `-warnaserror` build clean.

## Log

- 2026-12-24: Created.
- 2026-12-24: Backlog -> Doing.
- 2026-12-24: Doing -> Done. The help, manual and ADR say a wrong MASQUE login is answered 407, pinned over HTTP/3 and HTTP/1.1 under surl's own policy; there is no HTTP/2 form
