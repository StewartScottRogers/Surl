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
completed: 2026-12-03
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

- [x] The Notes name the cause with the evidence (log lines, a failing deterministic unit test, or a trace) that shows it.
- [x] A unit test that fails before the fix and passes after reproduces the cause deterministically (no sleeps; the injected `TimeProvider` or a gated fake transport), in `Surl.Protocol.Imap.UnitTests` or `Surl.Conformance.UnitTests`.
- [x] Running only cases 841, 1847 and 3206 through the runner 20 times in a row on Windows passes every time (the command used is written in the Notes).
- [x] One full `dotnet test Conformance/Surl.Conformance.UnitTests --filter "TestCategory=UpstreamTestCases"` run on Windows passes its passing-list check.
- [x] The changed library builds clean with `-warnaserror` and keeps 100% line and branch coverage, complexity at most 10, CRAP at most 30.

## Notes

**Cause.** The IMAP server wrote a custom `FETCH`'s literal and its tagged completion in two
writes. Upstream curl ends a custom request once it has the literal's bytes; when the tagged `OK`
arrives after that, curl closes the connection without `LOGOUT`. It is a race between the two
writes, so it showed only under load.

Evidence (temporary diagnostics, not committed):
- A failing run of 1847, server-side timestamps: `07:28:47.490116 write 104` (literal),
  `07:28:47.490902 write 29` (tagged OK, 786 us later), `07:28:47.501879 read threw ...
  SocketException (10053)`; `curl -v` stopped at `Connection #0 ... left intact`; exit code 0.
  Passing runs show `read 13 A005 LOGOUT` about 1 ms after the second write.
- `await Task.Delay(200)` between the two writes made 841, 1847 and 3206 fail with
  `expected "A005 LOGOUT", got no line` in the rounds shown, 3206 included: it was only luckier.
- Ruled out: the literal's length (841 and 3206 pass with the same bytes), and the runner
  collecting the record early (the exchange had ended, `the client closed the connection
  (ConnectionAborted)`).

**Fix.** `ImapSession.ReplyAfterDataAsync` writes untagged data and the tagged completion in one
write. Ordinary (non-upstream-case) sessions **were affected too**: `FETCH` wrote each message and
then, after saving `\Seen`, the completion, so a stand-in test's `curl -X 'FETCH 1 BODY[1]'` could
lose its `LOGOUT`. The last message's response is now held until the flags are saved and goes out
with the completion. The bytes on the wire are unchanged, only their grouping into writes, so no
ADR. The upstream case's `EXAMINE`/`LIST`/`LSUB`/`STATUS`/`SEARCH` data goes out the same way.

**Tests.** `ImapFetchTests.ServeAsync_Fetch_WritesTheLastMessageWithItsTaggedCompletionInOneWrite`
and `ImapUpstreamTestCaseServerTests.ServeAsync_CaseDataHoldingALiteral_IsWrittenWithItsTaggedCompletionInOneWrite`:
all 6 rows failed before the fix and pass after (IMAP: 863 passed).

**20 rounds.** `dotnet test Conformance/Surl.Conformance.UnitTests --filter "FullyQualifiedName~ImapCustomFetchCasesRepeat"`
(new `Integration` test `ImapCustomFetchCasesRepeatTests`) passed twice after the fix; before it,
it failed within 3, 14 and 18 rounds.

**Full runs after the fix.** `RunAsync_EveryCaseWithAComposedServerHalf_WritesOneResultLinePerCase`
passed in 6 of 7 runs. The first run had one failing case of 1185 whose number was not captured, so
it is not known whether it was an IMAP one; a later run failed the Curl-port-beside test on SSH
case 1459. Both are filed as BL-2346.

**Gates.** `dotnet build -warnaserror` 0 warnings; `dotnet format --verify-no-changes` clean; fast
tests 31,919 passed; IMAP and mail `Integration` tests 274 passed;
`Measure-CodeQuality.ps1 -Library Surl.Protocol.Imap.UnitLibrary`: 100% line, 100% branch, 0 failing
members, worst CRAP 9.

## Log

- 2026-12-03: Created.
- 2026-12-03: Backlog -> Doing.
- 2026-12-03: Doing -> Done. IMAP writes a FETCH literal and its tagged completion in one write, so upstream curl sends LOGOUT; cases 841, 1847 and 3206 pass 20 rounds
