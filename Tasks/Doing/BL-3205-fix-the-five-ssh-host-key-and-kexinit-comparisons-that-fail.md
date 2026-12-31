---
id: BL-3205
title: Fix the five SSH host key and KEXINIT comparisons that fail beside upstream curl on Windows
priority: Normal
assignee: Claude
pipeline: direct
depends-on: []
touches: [Conformance/Surl.Conformance.CurlPort.UnitTests/CurlPortBesideUpstreamCurlOverSshTests.cs]
requirement: none
created: 2026-12-31
completed:
---
# BL-3205 — Fix the five SSH host key and KEXINIT comparisons that fail beside upstream curl on Windows

## Goal

`CurlPortBesideUpstreamCurlOverSshTests` passes on Windows with both pinned binaries present.

## Context

Found while working BL-3203 (2026-12-31). Five tests fail on Windows: `HostKey_OnlyEllipticCurveOnTheWindowsBuild_Exits2NoCommonHostKeyAlgorithm` (both rows), `HostKey_NoPinAndNoKnownHostsFile_Exits2`, `KexInit_WindowsBuild_ListsTheWinCngAlgorithms` and `KexInit_CompressedSsh_ListsZlibBeforeNone`. At least one reports upstream `curl: (2) Failed initialization` against the port's `curl: (60)`. They are comparisons of the Curl port (ADR-0089), so upstream curl is right and the port is never evidence. The cause is not yet known.

## Acceptance criteria

- [ ] `dotnet test Conformance/Surl.Conformance.CurlPort.UnitTests --filter "FullyQualifiedName~OverSshTests"` has no failure on Windows, and the cause of each of the five is recorded under Notes.

## Notes

## Log

- 2026-12-31: Created.
- 2026-12-31: Backlog -> Doing.
