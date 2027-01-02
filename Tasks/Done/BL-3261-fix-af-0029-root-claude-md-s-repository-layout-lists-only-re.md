---
id: BL-3261
title: Fix AF-0029: Root CLAUDE.md's repository layout lists only Redis under Protocols/DataStore; Memcached is there too
priority: Normal
assignee: Claude
pipeline: docs
depends-on: []
touches: [CLAUDE.md]
requirement: none
created: 2027-01-01
completed: 2027-01-01
---
# BL-3261 — Fix AF-0029: Root CLAUDE.md's repository layout lists only Redis under Protocols/DataStore; Memcached is there too

## Goal

The defect the audit office reported as AF-0029 is fixed: its reproduction no longer reproduces, so a re-audit can close the finding.

## Context

Filed from audit finding AF-0029 (Medium, truthfulness auditor), which Stewart accepted. The finding is `Audit/Findings/AF-0029-root-claude-md-s-repository-layout-lists-only-redis-under-pr.md` on the `audit` branch.

Location: `CLAUDE.md:306`

The layout says 'DataStore/ <- Surl.Extended.Protocol.Redis'. The folder also holds Surl.Extended.Protocol.Memcached.UnitLibrary, and README.md's folder table describes it as 'the extended Redis and memcached servers', so the two documents disagree.

Reproduction, from the finding:

Run from the repository root:

```powershell
Select-String -Path CLAUDE.md -Pattern 'DataStore/' | ForEach-Object { $_.Line }; Get-ChildItem Protocols/DataStore -Directory -Filter *.UnitLibrary | ForEach-Object Name
```

- Expected: The line names every protocol server in the folder.
- Actual: The line names only Surl.Extended.Protocol.Redis; the folder holds Surl.Extended.Protocol.Memcached.UnitLibrary and Surl.Extended.Protocol.Redis.UnitLibrary.

The finding closes only when a later re-audit by the truthfulness auditor confirms the fix, never because this task reaches Done.

## Acceptance criteria

- [x] The finding's reproduction, run from the repository root, gives the expected result, not the actual one it recorded.
- [x] `dotnet build` and the fast tests (`dotnet test --filter "TestCategory!=Integration"`) pass.

## Notes

- CLAUDE.md repository layout: the DataStore/ line now names Surl.Extended.Protocol.Memcached and Surl.Extended.Protocol.Redis; the reproduction shows both. No other line changed.
- Verified on d837b3f9d: whole-solution build clean, fast tests 43154 passed, 0 failed, 13 skipped (109 projects), format check clean.

## Log

- 2027-01-01: Created.
- 2027-01-01: Backlog -> Doing.
- 2027-01-01: Doing -> Done. CLAUDE.md's repository layout now names both DataStore servers, memcached and Redis (AF-0029).
