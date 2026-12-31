# Method: the `behaviour` area

Items are the skip reasons of the second table of
`Documentation/Conformance/Upstream-Test-Case-Pass-Rate.md`, and `failed` for the Failed column of its "Current"
table. `test-server-choice`, and a skip reason `Gap/Baselines/behaviour-exclusions.json` names for the platform, are excluded, not a gap.

1. Read the pass-rate file, and `Documentation/Conformance/Upstream-Test-Case-Exclusions.md`.
2. For each item in the prompt, read where the reason is decided:
   `Conformance/Surl.Conformance.UpstreamTestCases.UnitLibrary` (`UpstreamTestCaseSkipReasons.cs` and the selection
   rules that return it).
3. Find cases it applies to in `Conformance/Surl.Conformance.UnitTests/UpstreamTestCases/data/`. The
   `upstream-test-cases-passing.<platform>.txt` lists beside the pass-rate file name the cases that pass; no file
   names each skipped case's reason, so say how you chose the cases you cite.
4. Group by what would have to be built or changed. Name the projects and files in the suggestion, so that the task
   filed for the cause can be given its `touches`.
5. A reason no work in Surl can remove is still a cause: say so in the suggestion. Excluding it is a later ADR's
   decision, never yours.
