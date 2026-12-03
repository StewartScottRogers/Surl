---
id: BL-2341
title: Play the test610.pl and test613.pl SFTP precheck and postcheck actions in Surl.Conformance
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2340]
touches: [Conformance/Surl.Conformance.UnitLibrary, Conformance/Surl.Conformance.UnitTests]
requirement: none
created: 2026-12-03
completed:
---
# BL-2341 — Play the test610.pl and test613.pl SFTP precheck and postcheck actions in Surl.Conformance

## Goal

The conformance runner recognises the `%PERL %SRCDIR/libtest/test610.pl ...` and `%PERL %SRCDIR/libtest/test613.pl ...` precheck and postcheck lines of upstream cases 608, 610-615, 624, 625, 627, 638, 639, 1446 and 1583 and performs them in C# as BL-2340's ADR-0080 amendment says, so those cases stop skipping `precheck`/`postcheck`.

## Context

BL-2340 amends ADR-0080 with the exact forms and meanings; read it first. The actions, from
`tests/libtest/test610.pl` and `test613.pl` at tag `curl-8_21_0`: `test610.pl` takes a list of
`mkdir <dir>`, `rmdir <dir>`, `rm <file>`, `move <from> <to>`, `gone <path>` (fails when the path
exists); `test613.pl prepare <dir>` creates the directory with its fixed files (one of them
read-only) and `postprocess <dir> <listing>` rewrites the listing for comparison. Paths use
`%PWD/%LOGDIR`, which the runner already substitutes.

Where: `Conformance/Surl.Conformance.UnitLibrary` decides each case's skip reason (find where
`precheck` and `postcheck` are set, the `UpstreamTestCaseSkipReasons` constants) and runs a case
(the case run). Add a parser that turns a recognised line into a list of actions and an executor
over an injected file-system seam, so the unit tests need no disk; a line it does not recognise
keeps today's skip reason. Postcheck failure fails the case with reason `postcheck`, as runtests
does.

Stand-in: none; this is conformance coverage.

## Acceptance criteria

- [ ] A parser test per action (`mkdir`, `rmdir`, `rm`, `move`, `gone`, `prepare`, `postprocess`) shows the line from a named case parsed into the expected actions, and an unrecognised line (e.g. `%PERL %SRCDIR/libtest/other.pl x`) left unrecognised.
- [ ] Executor tests over a fake file system show each action's effect, `gone` failing on an existing path, and `prepare` creating the files `test613.pl` creates with the one it makes read-only marked so.
- [ ] Skip-reason tests show cases 608, 610, 611, 612, 613, 614, 615, 624, 625, 627, 638, 639, 1446 and 1583 no longer skipped `precheck` or `postcheck` (each listed by number), and their `<precheck>`/`<postcheck>` run before/after curl in the case run.
- [ ] `dotnet test Conformance/Surl.Conformance.UnitTests --filter "TestCategory!=Integration"` passes with any pinned skip counts updated.
- [ ] `dotnet build Conformance/Surl.Conformance.UnitLibrary -warnaserror` is clean; 100% line and branch coverage, complexity at most 10, CRAP at most 30.

## Notes

The full runs and passing-list changes are BL-2343's. 613 and 614 also need BL-2332 to pass.

## Log

- 2026-12-03: Created.
- 2026-12-03: Backlog -> Doing.
