# ADR-0251 — The test cases whose postcheck the runner does not play are excluded from the gap score

- **Status:** Accepted
- **Date:** 2026-12-30
- **Decided by:** Claude under Stewart's delegation (root `CLAUDE.md`, "Decisions"), in BL-3181,
  for gap finding GF-0007.
- **Applies:** [ADR-0080](ADR-0080-how-surl-plays-the-server-half-of-upstream-curls-test-cases.md)
  (with its amendment of BL-2340), [ADR-0243](ADR-0243-surls-audit-and-gap-offices.md).

## Context

A case is skipped `postcheck` when its `<postcheck>` is a line the runner does not play. The postchecks
that inspect a file curl wrote from, or uploaded to, a server are played in C# (BL-2341, BL-2342).

The cases still skipped for that reason at tag `curl-8_21_0`, computed by the selector from the pins'
feature lines, are six on every platform. The `osx-arm64` pass-rate row says 14: it was measured before
those postchecks were played, and moves only from a run.

None lists a `<server>` or has a `<verify>` `<protocol>`, `<upload>` or `<proxy>` part:

| Case | Command | The postcheck checks |
| --- | --- | --- |
| 1013, 1014, 1022, 1023 | `--version` | what curl printed against the `curl-config` of upstream's build tree |
| 1026 | `--manual` | that two lines are in curl's manual |
| 1027 | `--help` | that two lines are in curl's help |

## Decisions

1. **The skip stays, and the runner plays none of these postchecks.** No server is started and Surl
   receives nothing, so a pass would be a verdict on curl, counted for Surl. The greps of 1026 and 1027
   could be written in C#, and the case would then skip `no-server-half` (ADR-0249). The other four also
   need `curl-config`, which no pin has. No pass rate or passing list changes.
2. **The gap scripts count `postcheck` `excluded` on every platform**, at most 6, listed in
   `Gap/Baselines/behaviour-exclusions.json`.
3. **A larger count is unmeasured again.** `UpstreamTestCasePostcheckSkipCountTests` computes the count
   from the pins and the imported cases, and fails if a case skipped for this reason lists a server or
   verifies what a server receives. Such a case would need playing, not excluding.

## Consequences

- The pass-rate rows, the passing lists and the selection rules are unchanged.
- The gap score no longer counts these cases.
- `osx-arm64`'s `postcheck` stays unmeasured until its row is re-measured (BL-3169).
