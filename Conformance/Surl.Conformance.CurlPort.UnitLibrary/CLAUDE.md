# Surl.Conformance.CurlPort.UnitLibrary

The ADR-0083 checks of the Curl port's client, in namespace `Surl.Conformance.CurlPort`. Moved here from
`Surl.Conformance.UnitLibrary` by BL-2563 (ADR-0206 decision 6, Project-Split-Plan task C10).

## The rule (ADR-0083, ADR-0003)

The Curl port's output is **never proof, never an expected value and never ADR evidence**. It is the thing
measured, not the measure: upstream curl, a build pinned in `UpstreamCurlBuilds.json`, is Surl's only oracle.
Wherever the port and upstream curl disagree, upstream is right and the disagreement is the port's defect;
Surl never changes to make the port pass. The port's client is pinned by SHA-256 in `CurlPortBuilds.json`
(never in `UpstreamCurlBuilds.json`; the two files never share a SHA-256), it connects as a live client only in
`[TestCategory("Integration")]` tests, and it is never a test client for an original protocol. A test here
that took the port's output as the expected value would bake the port's defects into Surl.

## What is here

- The pin and the locator: `CurlPortClientPins` reads `CurlPortBuilds.json` into `PinnedCurlPortClient`s,
  `CurlPortClientLocator` finds one and refuses a file whose SHA-256 is not its pin (or is an upstream pin's) with
  `UnpinnedCurlPortClientException`, `CurlPortClientRunner` runs it and gives a `CurlPortClientRunResult`
  (`ToUpstreamTestCaseClientRun` takes it to the shape `IUpstreamTestCaseClient` runs share).
- Phase 7 (ADR-0089): `CurlPortMeasurementCase`, `CurlPortMeasuredRun`, `CurlPortSurlSide`,
  `CurlPortResultNormaliser` (with `RequestBytesNormalisation` and `WebSocketFrameUnmasking`),
  `CurlPortComparison`, `CurlPortVerdict`, `CurlPortFinding`; the libcurl rows (`CurlPortLibcurl*`,
  `Libcurl*`, `PinnedLibcurlChoice`); and `CurlPortTestCaseClient` plus `UpstreamTestCasePortRow`,
  `UpstreamTestCasePortComparison` and `UpstreamTestCasePortFamilyCount` for the upstream-test-case corpus.

## What stays in `Surl.Conformance.UnitLibrary`

The pinned-upstream harness the Curl-port types build on: `UpstreamCurlLocator`, `UpstreamCurlRunner`,
`UpstreamCurlBuildPins`, `PinnedUpstreamCurlBuild`, `CurlVersionReport`, `ClientByteTranscript` (the relay's
record, also used by the upstream test-case tests' relay) and the test-case client seam
(`IUpstreamTestCaseClient`, `UpstreamTestCaseClientRun`, `UpstreamTestCaseOutcome`, `UpstreamTestCaseResult`),
which the upstream test-case interpreter uses too and which therefore may not reference this library.
Its internals are visible to this library and its tests.

It is held to the same quality gates as every library. The tests are in `Surl.Conformance.CurlPort.UnitTests`; those
that start a process or need the pinned port client are `Integration` and answer Inconclusive when the pinned
client is not on the machine.
