---
id: BL-2342
title: Play the address, resolver, file-time and file-creation precheck and postcheck one-liners in Surl.Conformance
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2340, BL-2341]
touches: [Conformance/Surl.Conformance.UnitLibrary, Conformance/Surl.Conformance.UnitTests]
requirement: none
created: 2026-12-03
completed: 2026-12-03
---
# BL-2342 — Play the address, resolver, file-time and file-creation precheck and postcheck one-liners in Surl.Conformance

## Goal

The conformance runner recognises the Perl one-liner and `%RESOLVE` precheck and postcheck lines of upstream cases 8, 241, 762, 1082, 1083, 1443, 1444 and 1683 and evaluates them in C# as BL-2340's ADR-0080 amendment says, so those cases stop skipping `precheck`/`postcheck`.

## Context

BL-2340 amends ADR-0080 with the exact patterns; read it first. The lines at `curl-8_21_0` (in
`Conformance/Surl.Conformance.UnitTests/UpstreamTestCases/data/`):
- 8: `%PERL -e 'if("%HOSTIP" !~ /\.0\.0\.1$/) {print "..."; exit(1)}'` - skip unless `%HOSTIP` ends `.0.0.1`.
- 1082: `%PERL -e "print '...' if('%CLIENTIP' ne '127.0.0.1');"` - skip unless `%CLIENTIP` is `127.0.0.1`.
- 241: `%RESOLVE --ipv6 ip6-localhost`; 1083: the `%CLIENT6IP` check, then the same resolve.
- 762, 1443, 1444 (postcheck): `exit((stat("<path>"))[9] != N)` - the file's last-write time in Unix seconds must be N (762's N is negative: -922349651).
- 1683 (precheck): creates `%LOGDIR/exist%TESTNUMBER.1` to `.100` each holding `to stay the same`; read its `<postcheck>` in the case file and play it as the ADR says.

Depends on BL-2341, which adds the recognise-or-keep-the-skip-reason structure in the same library;
extend it with these forms. Use an injected resolver seam for `%RESOLVE` so tests need no DNS, and
the injected file-system seam for stat and creation.

Stand-in: none; this is conformance coverage.

## Acceptance criteria

- [x] Parser tests show each of the eight cases' lines recognised into its form, with its parameters (address, expected time, paths), and a near-miss line (e.g. a different Perl expression) left unrecognised.
- [x] Evaluation tests show the address checks passing and skipping (with the printed text as the skip detail), the resolve passing and skipping through a fake resolver, the stat check passing and failing (including the negative time), and 1683's creation producing 100 files with the exact content.
- [x] Skip-reason tests show cases 8, 241, 762, 1082, 1083, 1443, 1444 and 1683 no longer skipped `precheck` or `postcheck` when their checks pass.
- [x] `dotnet test Conformance/Surl.Conformance.UnitTests --filter "TestCategory!=Integration"` passes with any pinned skip counts updated.
- [x] `dotnet build Conformance/Surl.Conformance.UnitLibrary -warnaserror` is clean; 100% line and branch coverage, complexity at most 10, CRAP at most 30.

## Notes

The full runs and passing-list changes are BL-2343's.

## Log

- 2026-12-03: Created.
- 2026-12-03: Backlog -> Doing. Claimed by a Claude subagent (coordinator session)
- 2026-12-03: Doing -> Done. Conformance runner now plays the address, resolver, file-time and numbered-file precheck/postcheck one-liners (cases 8, 241, 762, 1082, 1083, 1443, 1444, 1683) in C#
