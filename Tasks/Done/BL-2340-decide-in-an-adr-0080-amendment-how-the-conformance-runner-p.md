---
id: BL-2340
title: Decide in an ADR-0080 amendment how the conformance runner plays precheck and postcheck sections
priority: Normal
assignee: Claude
pipeline: docs
depends-on: []
touches: [Documentation/Planning/Decisions/ADR-0080-how-surl-plays-the-server-half-of-upstream-curls-test-cases.md, Documentation/Planning/Decisions/README.md]
requirement: none
created: 2026-12-03
completed: 2026-12-03
---
# BL-2340 — Decide in an ADR-0080 amendment how the conformance runner plays precheck and postcheck sections

## Goal

ADR-0080 has a dated amendment, "Decided by Claude under Stewart's delegation", that says which `<precheck>` and `<postcheck>` forms `Surl.Conformance` plays, how each is played in C# without Perl or Python, and which stay skipped and why, so BL-2341 and BL-2342 implement it.

## Context

ADR-0080's skip table (`precheck`, `postcheck`, `needs-perl`) skips every case with a
`<precheck>` or `<postcheck>` because "a precheck is a program or Perl script outside the imported
data". About 25 http, ftp and sftp cases skip only for that. BL-397 listed the SFTP ones and filed
nothing. Their sections at curl-8_21_0 (imported under
`Conformance/Surl.Conformance.UnitTests/UpstreamTestCases/data/`):

- Address checks (precheck): 8 `%PERL -e 'if("%HOSTIP" !~ /\.0\.0\.1$/) {print ...; exit(1)}'`; 1082 `%PERL -e "print '...' if('%CLIENTIP' ne '127.0.0.1');"`.
- Resolver checks (precheck, `http-ipv6`): 241 `%RESOLVE --ipv6 ip6-localhost`; 1083 `%PERL -e "if('%CLIENT6IP' ne '[::1]') {print ...} else {exec '%RESOLVE --ipv6 ip6-localhost'; ...}"`.
- File-time checks (postcheck): 762 `%PERL -e 'exit((stat("%LOGDIR/%TESTNUMBER"))[9] != -922349651)'`; 1443 the same with `960898200`; 1444 (ftp) `stat("%LOGDIR/curl%TESTNUMBER.out"))[9] != 1234567890`.
- File creation (precheck) and its check (postcheck): 1683 creates `%LOGDIR/exist%TESTNUMBER.1..100` holding "to stay the same".
- SFTP actions through `%SRCDIR/libtest/test610.pl` (`mkdir`, `rmdir`, `rm`, `move`, `gone`): 608, 610, 611, 612, 624, 625, 627, 638, 639.
- SFTP actions through `%SRCDIR/libtest/test613.pl` (`prepare`, `postprocess`): 613, 614, 615, 1446, 1583. `prepare` makes a directory of files including a read-only one; 613's datacheck expects `-r-???????` (BL-2332).

Read `test610.pl` and `test613.pl` at tag `curl-8_21_0` (https://github.com/curl/curl/tree/curl-8_21_0/tests/libtest)
and runtests' handling of `<precheck>` (non-empty output or non-zero exit skips the case) and
`<postcheck>` (non-zero exit fails it) in `tests/runtests.pl` at the same tag; cite file and line.
The standing rules: no Perl or Python runs (root `CLAUDE.md`); PowerShell or C#, and the corpus's
Perl already interpreted by subset in decision 4 shows the pattern (recognise named forms, refuse
everything else with a skip reason). Decision 4's `<strippart>` interpreter is the model.

## Acceptance criteria

- [x] The amendment lists each recognised form (the groups above), the exact pattern the runner matches, and its C# meaning (e.g. `stat(...)[9] != N` is "the file's last-write time in Unix seconds is N"), each with the case numbers it unlocks.
- [x] It decides whether `test610.pl` and `test613.pl` actions are reimplemented as named C# actions, cites their source at `curl-8_21_0`, and says how `test613.pl prepare` makes a read-only file on Windows, Linux and macOS.
- [x] It decides what `%RESOLVE --ipv6 ip6-localhost` means for 241 and 1083 (resolve with the BCL, skip when it fails, as runtests does) and what precheck output means (skip with reason `precheck`, the output in the reason).
- [x] It says which forms stay skipped, which skip reason they keep, and that an unrecognised precheck or postcheck keeps today's reason.
- [x] The ADR README's entry for ADR-0080 mentions the amendment.

## Notes

- 2026-12-03: Amendment written. Upstream source read from a sparse clone of tag `curl-8_21_0`
  (commit `68720b4837284335b2d63cb358f8f6ce65f5bc55`); nothing from it was run. Precheck
  handling is in `tests/runner.pm` (693-729, 1227), not `tests/runtests.pl`, which counts the skip.
- 2026-12-03: The ten recognised line patterns were matched with Windows PowerShell's .NET regex
  engine against every `<precheck>` and `<postcheck>` in `data/` (38 cases): they match the 23
  cases the amendment names and none of the other 15.
- 2026-12-03: Not verified: no case was run. Expected from the code and ADRs, for BL-2343 to
  record: 614 (`-Q "chmod 444 ..."`, answered `OP_UNSUPPORTED` under ADR-0054 decision 10)
  is expected to fail; 613 and 615 wait on the read-only file work (BL-2321, BL-2322, BL-2323,
  BL-2332).

## Log

- 2026-12-03: Created.
- 2026-12-03: Backlog -> Doing.
- 2026-12-03: Doing -> Done. ADR-0080 amendment decides which precheck and postcheck lines the conformance runner plays in C#, for BL-2341 and BL-2342 to build
