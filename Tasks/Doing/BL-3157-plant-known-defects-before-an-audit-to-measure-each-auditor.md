---
id: BL-3157
title: Plant known defects before an audit to measure each auditor's catch rate
priority: Normal
assignee: Claude
pipeline: direct
depends-on: [BL-3154, BL-3155]
touches: [Audit/PlantedDefects, Audit/Audit.projitems, .claude/agents/audit-seeder.md, .claude/Claude.projitems, Audit/Tools/Write-AuditFindings.ps1, Audit/Tools/Test-WriteAuditFindings.ps1]
requirement: none
created: 2026-12-30
completed:
---
# BL-3157 — Plant known defects before an audit to measure each auditor's catch rate

## Goal

A seeder agent plants catalogued defects in a throwaway worktree, and the scorecard states each auditor's catch rate.

## Context

Model: Curl's `.claude/agents/audit-seeder.md` and `Audit/PlantedDefects/` (catalogue stored encoded so searches do
not return it). Write Surl's own catalogue, at least one entry per auditor. The seeder never pushes and changes only
the worktree and manifest path it is given.

## Acceptance criteria

- [ ] `Read-PlantedCatalogue.ps1` decodes a catalogue with at least one entry for each of the five auditors.
- [ ] The seeder agent states what it may change and writes a manifest of id, auditor, file, line and catch fragment.
- [ ] Given a manifest, the findings writer records each auditor's caught of planted and writes no finding for a planted defect.
- [ ] An auditor that misses its planted defect or returns no report is marked unreliable, and its re-audits close nothing.
- [ ] The self-test covers the manifest cases and exits 0.

## Notes

## Log

- 2026-12-30: Created.
- 2026-12-30: Backlog -> Doing.
