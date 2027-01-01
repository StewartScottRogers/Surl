---
id: AF-0020
title: KafkaGroupCoordinator's comment says it is never reset, but it has a public Reset that the broker state calls
auditor: truthfulness
severity: Medium
status: accepted
reason: Stewart accepted it on 2027-01-01, on the session's advice.
key: truthfulness:Protocols/Messaging/Surl.Extended.Protocol.Kafka.UnitLibrary/KafkaGroupCoordinator.cs:never-reset-false-doc-comment
task: BL-3252
tasks: BL-3252
found: 2027-01-01
found-at: c9ba62cb12c41e8bac46b4e9bd8ba702d5790f1c
scorecard: 2027-01-01_0309.md
closed:
closed-how:
closed-by:
---
# AF-0020 - KafkaGroupCoordinator's comment says it is never reset, but it has a public Reset that the broker state calls

## Summary

The truthfulness auditor reported this at severity Medium: KafkaGroupCoordinator's comment says it is never reset, but it has a public Reset that the broker state calls

## Evidence

Location: `Protocols/Messaging/Surl.Extended.Protocol.Kafka.UnitLibrary/KafkaGroupCoordinator.cs:8`

The class summary says the groups are held 'in memory, never persisted, snapshotted or reset'. The same class has public void Reset() (line 582), which drops every group with its members and pending ids. KafkaBrokerState.Reset (line 28) and KafkaBrokerState.Restore (line 47) call it, so a reset or restore of the broker state drops the groups.

## Reproduction

Run from the repository root:

```powershell
Select-String -Path Protocols/Messaging/Surl.Extended.Protocol.Kafka.UnitLibrary/KafkaGroupCoordinator.cs,Protocols/Messaging/Surl.Extended.Protocol.Kafka.UnitLibrary/KafkaBrokerState.cs -Pattern 'never persisted, snapshotted or reset|public void Reset|Coordinator\.Reset' | ForEach-Object { "$($_.Filename):$($_.LineNumber): $($_.Line.Trim())" }
```

- Expected: No 'never ... reset' statement beside a Reset that is called.
- Actual: KafkaGroupCoordinator.cs:8 says never reset; KafkaGroupCoordinator.cs:582 is public void Reset(); KafkaBrokerState.cs:28 and :47 call Coordinator.Reset().

## Re-audits

## Log

- 2027-01-01: filed proposed.
- 2027-01-01: proposed -> accepted. Stewart accepted it on 2027-01-01, on the session's advice.
