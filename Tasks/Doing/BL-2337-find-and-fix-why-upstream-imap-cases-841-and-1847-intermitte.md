---
id: BL-2337
title: Find and fix why upstream IMAP cases 841 and 1847 intermittently miss A005 LOGOUT
priority: High
assignee: Claude
pipeline: feature
depends-on: []
touches: [Protocols/Mail/Surl.Protocol.Imap.UnitLibrary, Protocols/Mail/Surl.Protocol.Imap.UnitTests, Conformance/Surl.Conformance.UnitLibrary, Conformance/Surl.Conformance.UnitTests]
requirement: none
created: 2026-12-03
completed:
---
# BL-2337 — Find and fix why upstream IMAP cases 841 and 1847 intermittently miss A005 LOGOUT

## Goal

Upstream cases 841 and 1847 (IMAP custom `FETCH` answered with a literal) pass on every run on win-x64, so `RunAsync_EveryCaseWithAComposedServerHalf_WritesOneResultLinePerCase` stops failing its passing-list check on them.

## Context

Audit 2026-12-03 (HEAD a5f4b331f, win-x64, reference curl 8.21.0 SHA-256 `0E773709...8778`): in 2
of 3 full runs of `Conformance/Surl.Conformance.UnitTests/UpstreamTestCasesAgainstSurlTests.cs`
`RunAsync_EveryCaseWithAComposedServerHalf_WritesOneResultLinePerCase`, 841 and/or 1847 failed with
`fail protocol: expected "A005 LOGOUT", got no line`, so the passing-list comparison reported a
regression. The same flake was noted under BL-776 (1847 flaked once, `protocol`) and never filed.
Case 3206, also a custom `FETCH` (BL-897), was not reported flaky; compare it.

Both cases: curl sends a custom request (`-X 'FETCH 123 BODY[1]'` for 841,
`--request 'UID FETCH 1 BODY[]'` for 1847); Surl answers with a literal (`{70}` / `{71}`) as
BL-897 made it. The `<protocol>` section expects `A005 LOGOUT` as curl's last line. "Got no line"
means the recorded client bytes ended before `LOGOUT`. Candidates to rule in or out, with evidence:
- the server half ends the connection, or stops recording, as soon as it has written the tagged `OK` for the custom command, racing curl's `LOGOUT` (`ImapSession.UpstreamTestCase.cs`, `ImapUpstreamTestCaseServer.cs`);
- the literal's announced length differs from the bytes sent (line endings of the mail file on Windows), so curl sometimes treats the tail as the next response and closes;
- the runner collects the protocol record before the server half has flushed the last line read (`Surl.Conformance.UnitLibrary`'s case run / record collection).

The fix lands in the one project pair the cause is in (Imap or Conformance); `touches` names both
because the cause is not known yet.

Stand-in: if the cause is in `ImapSession`, the same race could cut a stand-in test's `LOGOUT`;
note in the Notes whether ordinary (non-upstream-case) IMAP sessions were affected.

## Acceptance criteria

- [ ] The Notes name the cause with the evidence (log lines, a failing deterministic unit test, or a trace) that shows it.
- [ ] A unit test that fails before the fix and passes after reproduces the cause deterministically (no sleeps; the injected `TimeProvider` or a gated fake transport), in `Surl.Protocol.Imap.UnitTests` or `Surl.Conformance.UnitTests`.
- [ ] Running only cases 841, 1847 and 3206 through the runner 20 times in a row on Windows passes every time (the command used is written in the Notes).
- [ ] One full `dotnet test Conformance/Surl.Conformance.UnitTests --filter "TestCategory=UpstreamTestCases"` run on Windows passes its passing-list check.
- [ ] The changed library builds clean with `-warnaserror` and keeps 100% line and branch coverage, complexity at most 10, CRAP at most 30.

## Notes

## Log

- 2026-12-03: Created.
- 2026-12-03: Backlog -> Doing.
