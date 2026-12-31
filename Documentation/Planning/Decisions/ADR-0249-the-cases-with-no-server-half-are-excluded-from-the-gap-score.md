# ADR-0249 — The test cases with no server half are excluded from the gap score

- **Status:** Accepted
- **Date:** 2026-12-30
- **Decided by:** Claude under Stewart's delegation (root `CLAUDE.md`, "Decisions"), in BL-3179,
  for gap finding GF-0005.
- **Applies:** [ADR-0080](ADR-0080-how-surl-plays-the-server-half-of-upstream-curls-test-cases.md)
  decisions 2 and 3, [ADR-0243](ADR-0243-surls-audit-and-gap-offices.md).

## Context

A case that lists no `<server>`, or only `file` or `none`, is skipped `no-server-half` (ADR-0080), and
the gap analysis counted it as unmeasured. runtests starts no server for such a case.

The cases skipped for that reason at tag `curl-8_21_0`, computed by the selector from the pins' feature
lines, are 88 on `win-x64`, `osx-arm64`, `osx-x64`, `linux-arm64` and `win-arm64`, and 122 on
`linux-x64`, where the 34 more are libtest cases with no `<server>` (ADR-0248). The pass-rate rows were
measured at earlier commits and say 87 for `osx-arm64` and 88 for `linux-x64`; they move only from a run.

They read a `file://` URL, stop on the command line before connecting (bad options, bad URLs,
unreadable configuration files), print help, expect a connection to `%NOLISTENPORT` or an unresolvable
name to fail, or run a libtest program against none of the test servers. None of them has a
`<verify>` `<protocol>`, `<upload>` or `<proxy>` part, so none checks a byte that a server receives.

## Decisions

1. **The skip stays.** There is nothing for Surl to answer. Playing these cases would run curl alone,
   and a pass would be counted for Surl without Surl taking part. No pass rate or passing list changes.
2. **The gap scripts count `no-server-half` `excluded` on every platform**, listed in
   `Gap/Baselines/behaviour-exclusions.json`: at most 122 on `linux-x64` and 88 elsewhere.
3. **A larger count is unmeasured again.** `UpstreamTestCaseNoServerHalfSkipCountTests` computes the
   counts from the pins and the imported cases, and fails if a case skipped for this reason verifies
   what a server receives. A new pinned tag that changes the count fails it until this decision is read
   against the new cases.

## Consequences

- The pass-rate rows, the passing lists and the selection rules are unchanged.
- The gap score no longer counts these cases.
