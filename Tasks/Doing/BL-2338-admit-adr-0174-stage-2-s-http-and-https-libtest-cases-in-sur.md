---
id: BL-2338
title: Admit ADR-0174 stage 2's http and https libtest cases in Surl.Conformance
priority: Normal
assignee: Claude
pipeline: feature
depends-on: []
touches: [Conformance/Surl.Conformance.UnitLibrary, Conformance/Surl.Conformance.UnitTests]
requirement: none
created: 2026-12-03
completed:
---
# BL-2338 — Admit ADR-0174 stage 2's http and https libtest cases in Surl.Conformance

## Goal

`UpstreamTestCaseLibtests.AdmittedNumbers` holds stage 1 plus every stage 2 case of ADR-0174 decision 5 (the libtest cases whose `<server>` is only `http` and/or `https`, about 230), and a fast test proves the list matches the imported data, so the Linux run plays them.

## Context

ADR-0174 (`Documentation/Planning/Decisions/ADR-0174-how-upstream-libtest-programs-are-built-pinned-and-run-by-the-conformance-runner.md`)
decision 5: stage 1 (2402, 2404, 2407, 2502) is admitted and passes on `linux-x64` (BL-1325,
BL-1326; `Documentation/Conformance/Upstream-Test-Case-Pass-Rate.md`). Stage 2 is "the `http` and
`https` libtest cases (about 230)". Today
`Conformance/Surl.Conformance.UnitLibrary/UpstreamTestCaseLibtests.cs` line 16 is
`AdmittedNumbers { get; } = new HashSet<int> { 2402, 2404, 2407, 2502 }`.

The pinned libtest entry in `UpstreamCurlBuilds.json` is the single multi-program binary
`libtests` (SHA-256 `040083EC...EF4D`), which holds every libtest program, so no new pin or download
is needed. Decision 6 still applies: a case with a `<precheck>`, `<postcheck>`, Perl command or
`%PERL` keeps its more specific skip reason; a case whose program the binary lacks is
`libtest-not-built:<name>`; Windows and macOS keep `libtest`.

Derive the set from `Conformance/Surl.Conformance.UnitTests/UpstreamTestCases/data/test*`: `<tool>`
naming a `lib...` program, and the trimmed non-empty `<server>` lines all in {`http`, `https`}.
Write it as a literal sorted list in the source (decision 5: "a batch of case numbers"), with
the XML doc naming stage 2, and add a fast test that computes the set from the imported data with
the existing case parser and asserts equality, so the list cannot drift.

Stand-in: no effect on Surl's surface; this is conformance coverage.

## Acceptance criteria

- [ ] `AdmittedNumbers` holds the four stage 1 numbers and the stage 2 numbers; its XML doc says stage 1 and 2 of ADR-0174 decision 5 and that stage 3 is not yet admitted.
- [ ] A fast test (no `Integration` category) in `Surl.Conformance.UnitTests` derives the stage 2 set from the imported data and asserts `AdmittedNumbers` equals it plus stage 1; the Notes give the count.
- [ ] Every fast test that pins how many cases skip `libtest` (pass-rate file and statement tests) is updated to the new count or shown unaffected, and `dotnet test Conformance/Surl.Conformance.UnitTests --filter "TestCategory!=Integration"` passes.
- [ ] On Windows, a full upstream-case run still skips every admitted case `libtest` (no libtests binary there), so its passing-list check is unchanged.
- [ ] `dotnet build Conformance/Surl.Conformance.UnitLibrary -warnaserror` is clean; 100% line and branch coverage, complexity at most 10, CRAP at most 30.

## Notes

The Linux verdicts come from BL-2339's CI run. Stage 3 (the `ftp`, `http-proxy`, `rtsp`, `imap`,
`smtp`, `mqtt` and `sftp` libtest cases) is not filed: ADR-0174 admits each "when its server row is
built"; file it after BL-2339 shows how stage 2 went.

## Log

- 2026-12-03: Created.
- 2026-12-03: Backlog -> Doing.
