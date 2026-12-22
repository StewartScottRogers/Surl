---
id: BL-2586
title: Name the test projects that now run the excluded Conformance members after the split
priority: Low
assignee: Claude
pipeline: docs
depends-on: []
touches: [Conformance/Surl.Conformance.CurlPort.UnitLibrary/CurlPortClientRunner.cs, Conformance/Surl.Conformance.CurlPort.UnitLibrary/CurlPortTestCaseClient.cs, Conformance/Surl.Conformance.UpstreamTestCases.UnitLibrary/UpstreamCurlTestCaseClient.cs, Conformance/Surl.Conformance.UpstreamTestCases.UnitLibrary/UpstreamLibtestTestCaseClient.cs, Conformance/Surl.Conformance.UpstreamTestCases.UnitLibrary/UpstreamTestCaseServer.cs, Conformance/Surl.Conformance.UpstreamTestCases.UnitLibrary/UpstreamTestCaseServers.cs]
requirement: none
created: 2026-12-10
completed: 2026-12-10
---
# BL-2586 — Name the test projects that now run the excluded Conformance members after the split

## Goal

Every comment in `Surl.Conformance.CurlPort.UnitLibrary` and `Surl.Conformance.UpstreamTestCases.UnitLibrary` that
names the tests covering a member names the test project those tests are in now, not `Surl.Conformance.UnitTests`.

## Context

Coverage audit of `factory/phase-1` at 6aab1685e (2026-12-10). The 2026-12-10 project split moved the Integration
tests out of `Surl.Conformance.UnitTests`, but the comments in the new libraries still point there. Four of them are
the reasons on `[ExcludeFromCodeCoverage]` attributes. The audit treats an exclusion's reason as part of the
exclusion, so a reason that points to the wrong project counts as a finding.

| File:line | Says | The tests are now in |
| --- | --- | --- |
| `Conformance/Surl.Conformance.CurlPort.UnitLibrary/CurlPortClientRunner.cs:92` (exclusion on `RunAsync`, declared at line 94) | Integration tests in Surl.Conformance.UnitTests | `Surl.Conformance.CurlPort.UnitTests` (the `CurlPortBesideUpstreamCurlOver*Tests`, e.g. `CurlPortBesideUpstreamCurlOverUpstreamTestCasesTests.cs:104`) |
| `Conformance/Surl.Conformance.CurlPort.UnitLibrary/CurlPortTestCaseClient.cs:23` (exclusion on `RunAsync`) | Integration tests in Surl.Conformance.UnitTests | `Surl.Conformance.CurlPort.UnitTests`, `CurlPortBesideUpstreamCurlOverUpstreamTestCasesTests` (line 109) |
| `Conformance/Surl.Conformance.UpstreamTestCases.UnitLibrary/UpstreamCurlTestCaseClient.cs:21` (exclusion on `RunAsync`) | Integration tests in Surl.Conformance.UnitTests | `Surl.Conformance.UpstreamTestCases.UnitTests`, `UpstreamTestCasesAgainstSurlTests` (line 291) |
| `Conformance/Surl.Conformance.UpstreamTestCases.UnitLibrary/UpstreamLibtestTestCaseClient.cs:37` (exclusion on `RunAsync`) | Integration tests in Surl.Conformance.UnitTests | `Surl.Conformance.UpstreamTestCases.UnitTests`, `UpstreamTestCasesAgainstSurlTests` (line 468) |
| `Conformance/Surl.Conformance.UpstreamTestCases.UnitLibrary/UpstreamTestCaseServer.cs:16` (XML doc of `IsBuilt`) | `Surl.Conformance.UnitTests`' `UpstreamTestCasesAgainstSurlTests` | `Surl.Conformance.UpstreamTestCases.UnitTests` |
| `Conformance/Surl.Conformance.UpstreamTestCases.UnitLibrary/UpstreamTestCaseServers.cs:7` (XML doc of the class) | `Surl.Conformance.UnitTests`' `UpstreamTestCasesAgainstSurlTests` | `Surl.Conformance.UpstreamTestCases.UnitTests` |

The exclusion comments in `Conformance/Surl.Conformance.UnitLibrary/UpstreamCurlRunner.cs` are still correct
(`UpstreamCurlRunnerTests` is still in `Surl.Conformance.UnitTests`), so they are out of scope.

## Acceptance criteria

- [x] Searching `Conformance/Surl.Conformance.CurlPort.UnitLibrary` and
      `Conformance/Surl.Conformance.UpstreamTestCases.UnitLibrary` for `Surl.Conformance.UnitTests` in `*.cs`
      files (leaving out `obj/`) finds nothing.
- [x] Each of the four exclusion comments in the table names the test project and test class in its "now in"
      column, and still says why no fast test can reach the member (it starts a process).
- [x] The two XML doc comments name `Surl.Conformance.UpstreamTestCases.UnitTests`' `UpstreamTestCasesAgainstSurlTests`.
- [x] Only comments change. `dotnet build` is clean and `dotnet test --filter "TestCategory!=Integration"` is green.

## Notes

- Filed by the coverage audit. These edits change comments only, not behaviour or coverage.
- The audit also noticed that `Surl.Conformance.UpstreamTestCases.UnitLibrary`'s generated AssemblyInfo still has
  `InternalsVisibleTo("Surl.Conformance.UnitTests")`. Whether that is still needed is not part of this task.

## Log

- 2026-12-10: Created.
- 2026-12-10: Backlog -> Doing.
- 2026-12-10: Doing -> Done. Comments in the Conformance CurlPort and UpstreamTestCases libraries now name the test projects that run the excluded members
