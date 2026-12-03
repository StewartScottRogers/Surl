---
id: BL-2351
title: Find why upstream SSH case 1459 intermittently fails errorcode beside the Curl port run
priority: Normal
assignee: Claude
pipeline: feature
depends-on: []
touches: [Protocols/FileTransfer/Surl.Protocol.Ssh.UnitLibrary, Protocols/FileTransfer/Surl.Protocol.Ssh.UnitTests, Conformance/Surl.Conformance.UnitTests]
requirement: none
created: 2026-12-03
completed:
---
# BL-2351 — Find why upstream SSH case 1459 intermittently fails errorcode beside the Curl port run

## Goal

Upstream case 1459 (`SFTP with corrupted known_hosts`) ends with the exit code its verify section names on every run on win-x64.

## Context

Seen under BL-2337 (2026-12-03, win-x64, pinned reference curl 8.21.0), in 1 of 4 runs of
`dotnet test Conformance/Surl.Conformance.UnitTests --filter "TestCategory=UpstreamTestCases"`:
`CurlPortBesideUpstreamCurlOverUpstreamTestCasesTests.RunBesideAsync_EveryCaseOnThePassingList_PortDefectsAreTheListedFindings`
failed with `Surl defect, upstream curl did not pass a case its passing list names: test1459 (ssh):
upstream fail errorcode, port pass`. The upstream run is the oracle here (ADR-0003); the port's
pass is not evidence of anything.

Also under BL-2337, one earlier full run of the same filter reported `ran 1185: pass 1184, fail 1`
in `RunAsync_EveryCaseWithAComposedServerHalf_WritesOneResultLinePerCase`; the failing case's number
was not captured. Run with `--results-directory <folder> --logger trx` and read
`upstream-test-case-failures.win-x64.txt` to name it.

## Acceptance criteria

- [ ] The Notes name the cause of 1459's differing exit code, with curl's stderr and the server half's notes from a failing run.
- [ ] 1459 run through the runner 20 times in a row on Windows passes every time (the command written in the Notes).

## Notes

## Log

- 2026-12-03: Created.
- 2026-12-03: Backlog -> Doing. Claimed by a Claude subagent (coordinator session)
