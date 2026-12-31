---
id: BL-3205
title: Fix the five SSH host key and KEXINIT comparisons that fail beside upstream curl on Windows
priority: Normal
assignee: Claude
pipeline: direct
depends-on: []
touches: [Documentation/Conformance/CurlPort]
requirement: none
created: 2026-12-31
completed: 2026-12-31
---
# BL-3205 — Fix the five SSH host key and KEXINIT comparisons that fail beside upstream curl on Windows

## Goal

`CurlPortBesideUpstreamCurlOverSshTests` passes on Windows with both pinned binaries present.

## Context

Found while working BL-3203 (2026-12-31). Five tests fail on Windows: `HostKey_OnlyEllipticCurveOnTheWindowsBuild_Exits2NoCommonHostKeyAlgorithm` (both rows), `HostKey_NoPinAndNoKnownHostsFile_Exits2`, `KexInit_WindowsBuild_ListsTheWinCngAlgorithms` and `KexInit_CompressedSsh_ListsZlibBeforeNone`. At least one reports upstream `curl: (2) Failed initialization` against the port's `curl: (60)`. They are comparisons of the Curl port (ADR-0089), so upstream curl is right and the port is never evidence. The cause is not yet known.

## Acceptance criteria

- [x] `dotnet test Conformance/Surl.Conformance.CurlPort.UnitTests --filter "FullyQualifiedName~OverSshTests"` has no failure on Windows, and the cause of each of the five is recorded under Notes.

## Notes

All five are differences of the port, not of Surl and not of a test: `CurlPortBuilds.json` moved the pin from port
commit `74f3f45` to `b2557fd` without `Ssh.md` being re-measured (ADR-0089 decision 10). Both pinned binaries are
present. The test code is unchanged; `Ssh.md` now lists the five (SSH-4, SSH-5), as ADR-0089 decision 6 asks.

- `HostKey_OnlyEllipticCurveOnTheWindowsBuild_...` (both rows), `KexInit_WindowsBuild_ListsTheWinCngAlgorithms`,
  `KexInit_CompressedSsh_ListsZlibBeforeNone`: the port's Windows build now lists `ssh-ed25519` after the RSA host
  key names (port BL-6604, ADR-1589); upstream 8.21.0 lists RSA only. The `ssh-ed25519` row also exits 0 where
  upstream exits 2.
- `HostKey_NoPinAndNoKnownHostsFile_Exits2`: the port follows curl 8.23.0 (port BL-6267, ADR-1536), connects and
  exits 60; the reference 8.21.0 exits 2 before connecting.

Result on Windows: `~OverSshTests|~FindingsFile` 80 passed, 0 failed, 8 skipped. Handoff entries 30 and 31 are
written and not yet filed on the port's board, which is Stewart's to do (ADR-0089 decision 7).

## Log

- 2026-12-31: Created.
- 2026-12-31: Backlog -> Doing.
- 2026-12-31: Doing -> Done. The five comparisons pass: Ssh.md lists the port differences the b2557fd pin shows (SSH-4, SSH-5)
