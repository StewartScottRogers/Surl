# ADR-0250 — The test cases whose command is a perl script are excluded from the gap score

- **Status:** Accepted
- **Date:** 2026-12-30
- **Decided by:** Claude under Stewart's delegation (root `CLAUDE.md`, "Decisions"), in BL-3180,
  for gap finding GF-0006.
- **Applies:** [ADR-0080](ADR-0080-how-surl-plays-the-server-half-of-upstream-curls-test-cases.md),
  [ADR-0243](ADR-0243-surls-audit-and-gap-offices.md).

## Context

A case whose `<command>` is of type `perl` or `shell` is skipped `perl-command`: its command is a
script run instead of curl. The gap analysis counted these as unmeasured, 27 on every platform. They
are the 28 such cases at tag `curl-8_21_0`, less case 1182, which upstream disables.

None lists a `<server>` or has a `<verify>` `<protocol>`, `<upload>` or `<proxy>` part. Each checks
curl's own source tree or tools:

| Command | Checks | Cases |
| --- | --- | --- |
| `testN.pl`, `checksrc.pl`, `managen` | curl's headers, sources, documentation and build files | all but the four below |
| `runtests.pl -L` | upstream's test runner, perl itself (1182, disabled, checks its `-E`) | 1169 |
| `test1707.pl %CURL` | the help text `curl -h <option>` prints, against curl's documentation | 1707, 1708, 1710 |

## Decisions

1. **The skip stays, and the runner reimplements none of these scripts.** Some are simple to write in
   C#, but the result would be a verdict on curl's source tree or binary, never on Surl: no server is
   started and Surl receives nothing. Counting such a pass for Surl would be false. No pass rate or
   passing list changes.
2. **The gap scripts count `perl-command` `excluded` on every platform**, at most 27, listed in
   `Gap/Baselines/behaviour-exclusions.json`.
3. **A larger count is unmeasured again.** `UpstreamTestCasePerlCommandSkipCountTests` computes the
   count from the pins and the imported cases, and fails if a case skipped for this reason lists a
   server or verifies what a server receives. Such a case would need playing, not excluding.

## Consequences

- The pass-rate rows, the passing lists and the selection rules are unchanged.
- The gap score no longer counts these cases.
