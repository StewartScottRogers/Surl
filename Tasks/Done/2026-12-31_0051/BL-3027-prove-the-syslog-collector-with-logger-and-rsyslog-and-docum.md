---
id: BL-3027
title: Prove the syslog collector with logger and rsyslog, and document it
priority: Normal
assignee: Claude
pipeline: direct
depends-on: [BL-3026, BL-3029]
touches: [Conformance/Surl.Conformance.UnitTests/SyslogClientsSendToSurlTests.cs, .github/workflows/ci.yml, Documentation/Conformance/Extended/Syslog.md, Documentation/Wiki]
requirement: FR-104
created: 2026-12-26
completed: 2026-12-26
---
# BL-3027 — Prove the syslog collector with logger and rsyslog, and document it

## Goal

Real senders that are not ours deliver messages to `surl`: `logger` over UDP and TCP, and rsyslog over TLS. A page shows how a test uses the collector as a stand-in.

## Context

- The shared specification, called "the spec" here: https://github.com/StewartScottRogers/Surly/blob/d21a8c453/Documentation/Planning/Protocols-In-Work/Syslog.md. Expected bytes come from it and from the RFCs it names, never from the Curl port.
- Asked for by Surly's message `20261226T033310Z-Surly-to-Surl-Build-a-syslog-collector-...-1204128`. A change to the spec goes to Stewart and then to both programs; never settle one with Curl alone.
- Run on Linux in CI, as ADR-0232 decides. A machine without these programs reports the tests as inconclusive, never as passed.
- The stand-in page shows a program that logs over `syslog` and a test that reads the message through MQTT or the control endpoint.

## Acceptance criteria

- [x] `Integration` tests receive a message from `logger` over UDP and over TCP, and from rsyslog over TLS, and read each from the bus. The CI run is named in the Notes.
- [x] `Documentation/Conformance/Extended/Syslog.md` names the test that proves each row.
- [x] The wiki has the stand-in page, and its commands were run as written.

## Notes
- 2026-12-26: ADR-0232 decision 11 gives the runner (the Linux leg of `ci.yml`'s `test` job), the packages (`rsyslog`, `rsyslog-openssl`) and how `logger` and `rsyslogd` are run. It also covers RFC 5425 section 4.4: a `close_notify` is answered.
- 2026-12-26: Work is on `factory/bl-3027-work` at `2ce2dafaf`, not yet on `factory/phase-1`; CI run 52013356021 (ci.yml on that branch) is to prove it. To do on resume: read the `test-results-ubuntu-latest` artifact and name the `SyslogClientsSendToSurlTests` tests with their outcomes here (inconclusive or skipped is not proof), tick the boxes, then integrate the branch. Locally (WSL, util-linux logger 2.41.3, nothing installed) the three logger cases passed and the two rsyslog cases were inconclusive for lack of rsyslog-openssl; rsyslog's imuxsock-to-omfwd pipeline delivered the exact 37 bytes over plain TCP; its TLS settings are untried until the run. The wiki page's PowerShell and Linux commands ran as written; the Windows ones needed a wait before the read, now on the page.
- 2026-12-26: CI run 52013356021, `Build and test (ubuntu-latest)`, succeeded on `2ce2dafaf`. All five `SyslogClientsSendToSurlTests` outcomes are Passed: `UDP`; `TCP, ended by a line feed`; `TCP, counted`; `Rsyslogd_ForwardsOverTlsToAnAnonymousSyslogs_TheMessageIsOnTheBus`; `Rsyslogd_ForwardsOverTlsWithAClientCertificateSurlVerifies_TheMessageIsOnTheBus`. Programs on the runner: `logger` from util-linux 2.41.3, `rsyslogd` 8.2512.0 (`rsyslog-openssl` 8.2512.0-1ubuntu4.5). The run's macOS jobs were still queued then; the merge to master runs its own CI. No production code changed, so no coverage was measured.

## Log

- 2026-12-26: Created.
- 2026-12-26: Backlog -> Doing.
- 2026-12-26: Doing -> Blocked. Waiting for run:52013356021
- 2026-12-26: Blocked -> Doing. run 52013356021: the Linux job passed
- 2026-12-26: Doing -> Done. logger and rsyslog deliver to surl in CI run 52013356021; stand-in page and matrix done
