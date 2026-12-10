# Surl.Conformance.UpstreamTestCases.UnitLibrary

The interpreter for upstream curl's test cases (ADR-0206 decision 6; moved here by BL-2562, Project-Split-Plan task C9).
Pinned upstream curl is the only oracle. Namespace `Surl.Conformance.UpstreamTestCases`.

What is here: parsing and preprocessing a case (`UpstreamTestCaseParser`, `UpstreamTestCasePreprocessor`, `UpstreamTestCase`
and its parts), selecting it (`UpstreamTestCaseSelector`, `UpstreamTestCaseSelectionRules`, `UpstreamTestCaseServers`,
`UpstreamTestCaseServerCommands`, `UpstreamTestCaseExclusions`, `UpstreamTestCaseDisabledList`), building its command line
(`UpstreamTestCaseCommandLine`), running its `<precheck>` and `<postcheck>` (`UpstreamTestCaseChecks` and the
`UpstreamTestCase*Action` types), verifying its `<verify>` section (`UpstreamTestCaseVerifyChecker`), the stated pass rate
(`UpstreamTestCasePassingList`, `UpstreamTestCasePassingListComparison`, `UpstreamTestCasePassRateFile`), the two upstream
clients (`UpstreamCurlTestCaseClient`, `UpstreamLibtestTestCaseClient`) and the generated test certificates
(`UpstreamTestCertificate*`). Its behaviour is described in `Surl.Conformance.UnitLibrary`'s `CLAUDE.md`, section "Upstream
test cases (ADR-0080)", which still carries the full text; read type names there as being in this library.

What stays in `Surl.Conformance.UnitLibrary`, which this library references one way (the harness, ADR-0206 decision 6):
the pin, locate and run types for upstream curl (`UpstreamCurlLocator`, `UpstreamCurlRunner`, `PinnedUpstreamCurlBuild`,
`UpstreamCurlBuildFeatures`, `CurlVersionReport`), every Curl-port type, and the four types both kinds of client and
the Curl-port comparison share: `IUpstreamTestCaseClient`, `UpstreamTestCaseClientRun`, `UpstreamTestCaseOutcome` and
`UpstreamTestCaseResult` (plus `UpstreamTestCasePortRow`, `UpstreamTestCasePortComparison` and
`UpstreamTestCasePortFamilyCount`, which are the Curl port's). BL-2563 (C10) moves the Curl-port types to
`Surl.Conformance.CurlPort.UnitLibrary`, after which the shared four can move here.

The tracked input, `UpstreamTestCases/`, is not in this project: it stays at
`Conformance/Surl.Conformance.UnitTests/UpstreamTestCases/` because root `CLAUDE.md` and `.claude/settings.json` name that exact
path (BL-2562; ADR-0206 log). `Surl.Conformance.UpstreamTestCases.UnitTests` copies it beside its assembly and reads it there.

It is held to the same quality gates as every library.
