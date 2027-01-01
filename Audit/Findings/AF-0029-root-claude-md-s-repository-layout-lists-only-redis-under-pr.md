---
id: AF-0029
title: Root CLAUDE.md's repository layout lists only Redis under Protocols/DataStore; Memcached is there too
auditor: truthfulness
severity: Medium
status: accepted
reason: Stewart accepted it on 2027-01-01, on the session's advice.
key: truthfulness:CLAUDE.md:datastore-layout-false-statement
task: BL-3261
tasks: BL-3261
found: 2027-01-01
found-at: c9ba62cb12c41e8bac46b4e9bd8ba702d5790f1c
scorecard: 2027-01-01_0309.md
closed:
closed-how:
closed-by:
---
# AF-0029 - Root CLAUDE.md's repository layout lists only Redis under Protocols/DataStore; Memcached is there too

## Summary

The truthfulness auditor reported this at severity Medium: Root CLAUDE.md's repository layout lists only Redis under Protocols/DataStore; Memcached is there too

## Evidence

Location: `CLAUDE.md:306`

The layout says 'DataStore/ <- Surl.Extended.Protocol.Redis'. The folder also holds Surl.Extended.Protocol.Memcached.UnitLibrary, and README.md's folder table describes it as 'the extended Redis and memcached servers', so the two documents disagree.

## Reproduction

Run from the repository root:

```powershell
Select-String -Path CLAUDE.md -Pattern 'DataStore/' | ForEach-Object { $_.Line }; Get-ChildItem Protocols/DataStore -Directory -Filter *.UnitLibrary | ForEach-Object Name
```

- Expected: The line names every protocol server in the folder.
- Actual: The line names only Surl.Extended.Protocol.Redis; the folder holds Surl.Extended.Protocol.Memcached.UnitLibrary and Surl.Extended.Protocol.Redis.UnitLibrary.

## Re-audits

## Log

- 2027-01-01: filed proposed.
- 2027-01-01: proposed -> accepted. Stewart accepted it on 2027-01-01, on the session's advice.
