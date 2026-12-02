---
id: BL-2289
title: Prove with pinned curl that resetting only the accounts of a --directory server refuses an added account
priority: Low
assignee: Claude
pipeline: feature
depends-on: [BL-2292]
touches: [Conformance/Surl.Conformance.UnitTests]
requirement: FR-061
created: 2026-11-29
completed: 2026-12-02
---
# BL-2289 — Prove with pinned curl that resetting only the accounts of a --directory server refuses an added account

## Goal

A stand-in recipe shows pinned upstream curl refused for an account added at run time after a `SurlServer` with a data
directory resets only its accounts.

## Context

ADR-0195 decisions 3 and 4. Write `StandInAccountResetRecipeTests` in `Conformance/Surl.Conformance.UnitTests`,
modelled on `StandInLdapDirectoryRecipeTests`, `TestCategory("Integration")`. Start through `Surl.Api` with
`DataDirectory` set to a temporary directory holding one file, one configured account (so the scheme goes on asking
for a login after the reset) and HTTP. Add a second account with `server.Accounts.Add`, fetch the file with
`curl --digest -u <added>:<password>` (exit 0), call `ResetAsync([StoreKind.Accounts])`, fetch again with
`--fail` (exit 22, HTTP 401), and show the configured account still served and the file still on disk. Use only
`PinnedUpstreamCurl`. Platform-neutral: no Windows-only path.

Stand-in: proves that a fixture over a mounted directory can forget the accounts a test added.

## Acceptance criteria

- [x] `StandInAccountResetRecipeTests` exists with the steps above and passes with `dotnet test Conformance/Surl.Conformance.UnitTests --filter "FullyQualifiedName~StandInAccountResetRecipeTests"` on Windows.
- [x] The test asserts exit 0 before the reset, exit 22 for the added account and exit 0 for the configured account after it.
- [x] `dotnet build` is clean and the fast tests pass.

## Notes

Added `StandInAccountResetRecipeTests` (one test, three fetches). Used plain HTTP with `--digest` and `--fail`; the 401 is asserted from curl stderr. No new project touched.

## Log

- 2026-11-29: Created.
- 2026-12-02: Backlog -> Doing.
- 2026-12-02: Doing -> Done. StandInAccountResetRecipeTests proves pinned curl is refused for an added account after ResetAsync([Accounts]) on a --directory server
