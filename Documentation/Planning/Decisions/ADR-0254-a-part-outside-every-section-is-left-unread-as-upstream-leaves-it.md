# ADR-0254 — A part outside every section is left unread, as upstream leaves it

- **Status:** Accepted
- **Date:** 2026-12-31
- **Decided by:** Claude under Stewart's delegation (root `CLAUDE.md`, "Decisions"), in BL-3185,
  for gap finding GF-0011.
- **Applies:** [ADR-0080](ADR-0080-how-surl-plays-the-server-half-of-upstream-curls-test-cases.md)
  decision 3, [ADR-0243](ADR-0243-surls-audit-and-gap-offices.md).

## Context

At tag `curl-8_21_0` four imported cases hold a part outside every section: 758 (`<features>` after
`</reply>`), 1569 and 1570 (`<stdout>` after `</verify>`) and 1614 (`<errorcode>` after `</client>`).
`UpstreamTestCaseParser` refused them, so each was skipped `unparsable` and nothing of it was run.
Upstream's `getpart` (`tests/getpart.pm`) reads a part only between its section's tags, so
`runtests` runs all four and never reads those parts.

## Decisions

1. **The four cases parse, as upstream reads them.** A part outside every section is kept in
   `UpstreamTestCase.UnreadParts`. Nothing selects, runs or verifies by it. So case 758 does not
   require OpenSSL and the stray `<stdout>` and `<errorcode>` are not checked. Checking them would
   check what upstream does not, and 1570's `<stdout>` is not what its `type=D` listing gives.
2. **No part is lost unseen.** `UpstreamTestCaseCorpusTests` lists the four cases and the parts each
   leaves unread, and fails on any other. A part or section left open, a stray closing tag and text
   outside `<testcase>` still refuse the case.
3. **The cases then fall under the reasons that fit them.** 758, 1569 and 1570 are libtest cases:
   they run where the `libtests` binary is pinned (ADR-0248) and skip `libtest` elsewhere. 1614 is a
   unit test case (ADR-0253). So `Gap/Baselines/behaviour-exclusions.json` allows three more
   `libtest` on each platform pinning no libtests (352 on `win-x64`, 353 on the other four) and one
   more `unittest` (82).

## Consequences

- No case is skipped `unparsable`.
- On `linux-x64` cases 758, 1569 and 1570 become runnable. They join its passing list only after a
  CI run shows them passing.
