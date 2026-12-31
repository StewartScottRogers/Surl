# ADR-0253 — The unit test cases are excluded from the gap score

- **Status:** Accepted
- **Date:** 2026-12-31
- **Decided by:** Claude under Stewart's delegation (root `CLAUDE.md`, "Decisions"), in BL-3184,
  for gap finding GF-0010.
- **Applies:** [ADR-0080](ADR-0080-how-surl-plays-the-server-half-of-upstream-curls-test-cases.md)
  decision 3, [ADR-0243](ADR-0243-surls-audit-and-gap-offices.md).

## Context

A case that needs the `unittest` feature, or names a `unit` tool, is skipped `unittest` (ADR-0080), and
the gap analysis counted it as unmeasured. At tag `curl-8_21_0` the selector skips 81 cases for that
reason, the same 81 on all six platforms.

Checked for all 81:

- **No server.** None has a `<server>` part other than `none` or `file`, and none has a `<verify>`
  `<protocol>`, `<upload>` or `<proxy>` part. `tests/runner.pm` starts a test server only for a
  `<server>` line, so upstream runs none.
- **No curl command.** `tests/runner.pm` runs a case that has the `unittest` keyword, or a `<tool>`
  named `unit...` or `tool...`, as the `units` or `tunits` program, which calls functions inside
  libcurl or the curl tool. All 81 are such cases.
- **Nothing sent by the programs themselves.** The sources in `tests/unit` and `tests/tunit` at the tag
  were read for calls that reach a network. One drives a transfer, `unit2600.c`: it calls
  `curl_easy_perform` on `http://abc.test:123` after replacing the TCP transport with a filter that
  opens no connection and fails after a delay, with documentation-only or loopback addresses given to
  it in place of DNS. `unit1620.c` calls `Curl_connect` with an empty URL, which it expects to be
  refused as malformed. `unit1607.c` and `unit1609.c` add a handle to a multi handle to fill the DNS
  cache and never run it. This reading is of the sources, not a capture of a running program.

## Decisions

1. **The skip stays.** There is nothing for Surl to answer, and a pass would say nothing about Surl.
   No unit program is built or pinned. No pass rate or passing list changes.
2. **The gap scripts count `unittest` `excluded` on every platform**, listed in
   `Gap/Baselines/behaviour-exclusions.json`: at most 81.
3. **A larger count is unmeasured again.** `UpstreamTestCaseUnitTestSkipCountTests` computes the counts
   from the pins and the imported cases, and fails if a case skipped for this reason lists a server,
   verifies what a server receives or runs anything but a unit program. A new pinned tag that changes
   the count fails it until this decision is read against the new cases and their sources.

## Consequences

- The pass-rate rows, the passing lists and the selection rules are unchanged.
- The gap score no longer counts these cases.
