---
id: BL-2242
title: Say in --aihelp and the manual what the head timeout covers
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2246, BL-2247, BL-2248, BL-2249, BL-2250, BL-2251, BL-2252, BL-2253, BL-2254, BL-2255, BL-2256, BL-2231, BL-2232, BL-2233, BL-2234, BL-2235, BL-2236, BL-2237, BL-2238, BL-2239, BL-2240, BL-2241, BL-2279]
touches: [Application/Surl.Cli.UnitLibrary, Application/Surl.Cli.UnitTests]
requirement: NFR-012
created: 2026-11-29
completed: 2026-12-02
---
# BL-2242 — Say in --aihelp and the manual what the head timeout covers

## Goal

`surl --aihelp` and the manual say what the head timeout covers as ADR-0006 Amendment 6 decides it and the code does it.

## Context

ADR-0006 Amendment 6 (`Documentation/Planning/Decisions/ADR-0006-hardening-for-internet-facing-use.md`). A first head is timed with `context.GetFirstHeadTimeLeft()`, later ones with `Limits.HeadTimeout`. Keep any existing clamp for timer delays, applied to the time left.

Stand-in: with a short `--head-timeout`, the drop time is exact on the injected `TimeProvider`, and the help must let a test author work it out. No new store, event or fault.

Start in `Application/Surl.Cli.UnitLibrary`: `AiHelpProse.cs` line 206 (the limits list) and the per-protocol paragraphs that name `--head-timeout` (search the file); `ManualText.cs` line 864, pinned in `ManualTextTests.cs`. The `--aihelp` completeness and example tests named in the root `CLAUDE.md` still apply. On 2026-11-29 the IMAP paragraph (line 318) said a whole command is bounded, which the code did not do; BL-2244 decided that one clock bounds a whole command (ADR-0055 Amendment 3), BL-2279 builds it before this task runs, and the paragraph must be true of that: `APPEND`'s message is outside the clock, and the line after it and each `AUTHENTICATE` continuation line have their own.

## Acceptance criteria

- [x] The `--aihelp` limits text says that on a connection the clock starts when surl begins to serve it, after any `accept`-stage delay fault, covers an implicit-TLS handshake and the first head, and that each later head gets the whole timeout.
- [x] The same text says the TLS handshake after `STARTTLS`, `STLS`, `AUTH TLS` or `StartTLS`, and on a protected FTP data connection, has a head timeout of its own, and names the exceptions of decision 5: QUIC, HTTP/2 header blocks, DNS over TCP and TLS, SOCKS, DTLS and TELNET.
- [x] Every per-protocol paragraph that names `--head-timeout` is true of the code, and a test in `Surl.Cli.UnitTests` pins each paragraph this task changes where a pin exists today.
- [x] The manual states the same rule, and `ManualTextTests` pins the new text.
- [x] `dotnet build` is clean, `dotnet test --filter "TestCategory!=Integration"` is green with no new test needing `TestCategory=Integration`, and `Measure-CodeQuality.ps1 -Library Surl.Cli.UnitLibrary` shows 100% line and branch coverage and no method past complexity 10.
- [x] The XML docs, and the project's README and `CLAUDE.md` where they speak of the head timeout (`SurlCommandLine.cs` line 136 among them), say what the clock covers.

## Notes

- Per-protocol paragraphs checked against ADR-0006 Amendment 6 and ADR-0055 Amendment 3: only IMAP (line 318) was untrue and is reworded; the rest (HTTP/2, SOCKS, SSH, POP3, SMTP, LDAP, MQTT and others) already say only what the code does. Pins: two new tests in AiHelpTextTests, ManualTextTests.
- Measure-CodeQuality shows 98.92% branch for Surl.Cli.UnitLibrary from CommandLineParser.ActOnAcceptedArgument and HelpText.CategoryPageLines, code this task did not touch; 100% line. Left for a coverage task.

## Log

- 2026-11-29: Created.
- 2026-11-29: BL-2244 added BL-2279 to depends-on (ADR-0055 Amendment 3).
- 2026-12-02: Backlog -> Doing.
- 2026-12-02: Doing -> Done. Head timeout coverage now stated in --aihelp, the manual, XML docs and CLAUDE.md
