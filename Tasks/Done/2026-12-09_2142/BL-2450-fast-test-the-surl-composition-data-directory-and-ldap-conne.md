---
id: BL-2450
title: Fast-test the Surl.Composition data-directory and LDAP-connector members and drop their coverage exclusions
priority: Normal
assignee: Claude
pipeline: feature
depends-on: []
touches: [Application/Surl.Composition.UnitLibrary, Application/Surl.Composition.UnitTests]
requirement: none
created: 2026-12-07
completed: 2026-12-07
---
# BL-2450 — Fast-test the Surl.Composition data-directory and LDAP-connector members and drop their coverage exclusions

## Goal

`Measure-CodeQuality.ps1 -Library Surl.Composition.UnitLibrary` reports 100% line and 100% branch from the fast
tests with the four members below measured instead of excluded, so the 100 / 100 it shows today stops resting on
`[ExcludeFromCodeCoverage]`.

## Context

Coverage audit of `factory/phase-1` at 17d97f4ca (2026-12-07, `Measure-CodeQuality.ps1`, fast tests): the library
reads 100 / 100 across 803 members, but four members containing real branches are excluded with the reason that
they are only tested in `Integration` tests. That reason does not show that a fast test cannot reach them: fast tests
in this same test project already write under `Path.GetTempPath()` (`S3UploadStoreTests`, `OciStoreTests`,
`AzureStagedUploadStoreTests`, `GcsStagedUploadStoreTests`), and BL-2401 turned `Surl.Networking`'s loopback
`Integration` tests into fast tests (`Foundation/Surl.Networking.UnitLibrary/CLAUDE.md`).

| Member | Excluded at | What is inside the exclusion | Tests today |
| --- | --- | --- | --- |
| `DataDirectoryLock.Take` | `Application/Surl.Composition.UnitLibrary/DataDirectoryLock.cs:31` | four outcomes: `Taken`, `InUse` (the `IOException` catch), `CouldNotCreate` for the state folder (`IOException` or `UnauthorizedAccessException`), `CouldNotCreate` for the lock file (`UnauthorizedAccessException`) | `DataDirectoryLockTests`, five `Integration` tests in the class |
| `DataDirectoryProbe.CanOpen` | `Application/Surl.Composition.UnitLibrary/DataDirectoryProbe.cs:17` | true, and false on `IOException` or `UnauthorizedAccessException` | `DataDirectoryProbeTests`, three `Integration` tests |
| `TlsClientLdapDirectoryConnector` (whole class) | `Application/Surl.Composition.UnitLibrary/TlsClientLdapDirectoryConnector.cs:16` | `ConnectAsync` maps a `TlsClientException` to `AuthenticationException` only when `IsTlsRefusal` (`UntrustedCertificate`, `CertificateNameMismatch`, `HandshakeFailed`) and lets every other failure through; `Connection.StartTlsAsync` wraps every `TlsClientException` | `TlsClientLdapDirectoryConnectorTests`, four `Integration` tests on `127.0.0.1:0` |
| `ReadableByOthersWarning.ReadDiskMode` | `Application/Surl.Composition.UnitLibrary/ReadableByOthersWarning.cs:67` | Windows arm (returns null) and the off-Windows `File.GetUnixFileMode` arm with its catch | `ReadDiskMode_OnWindows_ReportsNoMode` (fast, Windows) and `ReadDiskMode_OffWindows_...` (off Windows) |

## Acceptance criteria

- [x] `[ExcludeFromCodeCoverage]` is gone from `DataDirectoryLock.Take` and `DataDirectoryProbe.CanOpen`, and their
      tests in `DataDirectoryLockTests` and `DataDirectoryProbeTests` run as fast tests (no `Integration` category),
      on temporary directories under `Path.GetTempPath()` and platform-neutral. Any arm that still cannot be reached
      on demand (for example the lock file's `UnauthorizedAccessException`) is extracted into its own small member
      that stays excluded, with a justification naming the outcome no fast test can produce.
- [x] `[ExcludeFromCodeCoverage]` is gone from `TlsClientLdapDirectoryConnector`. Its loopback tests are fast tests,
      and named fast tests show that (a) one `TlsClientFailure` that is not a refusal (for example `Refused`)
      reaches the caller as an `IOException` (whatever `TlsClientConnector` throws), not `AuthenticationException`,
      and (b) `UntrustedCertificate` or `CertificateNameMismatch` becomes `AuthenticationException`. Tests that need
      DNS or a host name may stay `Integration`.
- [x] `ReadableByOthersWarning.ReadDiskMode` is no longer excluded as a whole: its Windows arm is measured (already
      reached by `ReadDiskMode_OnWindows_ReportsNoMode`), and only the off-Windows arm, extracted into its own
      member, stays excluded, with its justification.
- [x] `Measure-CodeQuality.ps1 -Library Surl.Composition.UnitLibrary` (after a full run) shows 100 / 100, no method
      past complexity 10, and at most 2 `[ExcludeFromCodeCoverage]` uses in `Application/Surl.Composition.UnitLibrary`
      (down from 4), each with a comment saying why no fast test reaches it.
- [x] No behaviour changes: the extracted members keep the outcomes listed in the table.
- [x] `dotnet build` is clean and `dotnet test --filter "TestCategory!=Integration"` is green, with no Windows-only
      path or behaviour outside an `[OSCondition]` test.

## Notes

- Filed by the coverage audit for `test-writer`. Production code changes are limited to the attributes and the
  extractions the criteria name.
- Update `Application/Surl.Composition.UnitLibrary/CLAUDE.md` line 299 ("tested over loopback in `Integration`
  tests") to match.

## Log

- 2026-12-07: Created.
- 2026-12-07: Backlog -> Doing.
- 2026-12-07: Doing -> Done. Lock, probe, LDAP connector and ReadDiskMode measured by fast tests; 2 exclusions down to 1; Composition 100/100
