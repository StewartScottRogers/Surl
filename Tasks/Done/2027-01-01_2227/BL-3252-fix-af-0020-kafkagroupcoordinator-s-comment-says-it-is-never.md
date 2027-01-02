---
id: BL-3252
title: Fix AF-0020: KafkaGroupCoordinator's comment says it is never reset, but it has a public Reset that the broker state calls
priority: Normal
assignee: Claude
pipeline: docs
depends-on: []
touches: [Protocols/Messaging/Surl.Extended.Protocol.Kafka.UnitLibrary/KafkaGroupCoordinator.cs]
requirement: none
created: 2027-01-01
completed: 2027-01-01
---
# BL-3252 — Fix AF-0020: KafkaGroupCoordinator's comment says it is never reset, but it has a public Reset that the broker state calls

## Goal

The defect the audit office reported as AF-0020 is fixed: its reproduction no longer reproduces, so a re-audit can close the finding.

## Context

Filed from audit finding AF-0020 (Medium, truthfulness auditor), which Stewart accepted. The finding is `Audit/Findings/AF-0020-kafkagroupcoordinator-s-comment-says-it-is-never-reset-but-i.md` on the `audit` branch.

Location: `Protocols/Messaging/Surl.Extended.Protocol.Kafka.UnitLibrary/KafkaGroupCoordinator.cs:8`

The class summary says the groups are held 'in memory, never persisted, snapshotted or reset'. The same class has public void Reset() (line 582), which drops every group with its members and pending ids. KafkaBrokerState.Reset (line 28) and KafkaBrokerState.Restore (line 47) call it, so a reset or restore of the broker state drops the groups.

Reproduction, from the finding:

Run from the repository root:

```powershell
Select-String -Path Protocols/Messaging/Surl.Extended.Protocol.Kafka.UnitLibrary/KafkaGroupCoordinator.cs,Protocols/Messaging/Surl.Extended.Protocol.Kafka.UnitLibrary/KafkaBrokerState.cs -Pattern 'never persisted, snapshotted or reset|public void Reset|Coordinator\.Reset' | ForEach-Object { "$($_.Filename):$($_.LineNumber): $($_.Line.Trim())" }
```

- Expected: No 'never ... reset' statement beside a Reset that is called.
- Actual: KafkaGroupCoordinator.cs:8 says never reset; KafkaGroupCoordinator.cs:582 is public void Reset(); KafkaBrokerState.cs:28 and :47 call Coordinator.Reset().

The finding closes only when a later re-audit by the truthfulness auditor confirms the fix, never because this task reaches Done.

## Acceptance criteria

- [x] The finding's reproduction, run from the repository root, gives the expected result, not the actual one it recorded.
- [x] `dotnet build` and the fast tests (`dotnet test --filter "TestCategory!=Integration"`) pass.

## Notes

Summary comment now says the groups are never persisted or snapshotted and that Reset drops them (ADR-0159 decision 2). Reproduction no longer shows the never-reset statement. Build clean; fast tests 43154 passed, 0 failed, 13 skipped; format clean. ADR-0145 decision 0 still carries the older wording (a record amended by ADR-0159; outside this task's touches).

## Log

- 2027-01-01: Created.
- 2027-01-01: Backlog -> Doing.
- 2027-01-01: Doing -> Done. KafkaGroupCoordinator's summary says Reset drops every group (AF-0020)
