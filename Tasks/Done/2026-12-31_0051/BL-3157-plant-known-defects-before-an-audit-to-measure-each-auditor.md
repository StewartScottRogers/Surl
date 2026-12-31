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
completed: 2026-12-30
---
# BL-3157 — Plant known defects before an audit to measure each auditor's catch rate

## Goal

A seeder agent plants catalogued defects in a throwaway worktree, and the scorecard states each auditor's catch rate.

## Context

Model: Curl's `.claude/agents/audit-seeder.md` and `Audit/PlantedDefects/` (catalogue stored encoded so searches do
not return it). Write Surl's own catalogue, at least one entry per auditor. The seeder never pushes and changes only
the worktree and manifest path it is given.

## Acceptance criteria

- [x] `Read-PlantedCatalogue.ps1` decodes a catalogue with at least one entry for each of the five auditors.
- [x] The seeder agent states what it may change and writes a manifest of id, auditor, file, line and catch fragment.
- [x] Given a manifest, the findings writer records each auditor's caught of planted and writes no finding for a planted defect.
- [x] An auditor that misses its planted defect or returns no report is marked unreliable, and its re-audits close nothing.
- [x] The self-test covers the manifest cases and exits 0.

## Notes

- The catalogue has 13 entries: quality 3, security 3, conformance 2, truthfulness 3, process 2.
- Unlike the Curl port's seeder, Surl's commits nothing: the plants stay uncommitted and are hidden from
  `git status` and `git diff` with `git update-index --assume-unchanged` (checked in a throwaway repository:
  `commit -am` there commits nothing and `git worktree remove --force` removes it). The audit skill (not yet built)
  must pass `-PlantedManifest` to `Write-AuditFindings.ps1` and remove the worktree by name.
- Limits, said in `Audit/README.md`: the quality auditor's mutation worktree is made from HEAD and holds no plant; a
  planted defect reported in words matching neither its file nor its catch fragment is filed as a finding.
- `Audit/README.md` was updated too, outside `touches`, because it said the seeder and catalogue did not exist.
- The catch rate is in the scorecard's `Caught of planted` column. `Read-PlantedCatalogue.ps1` was run under Windows
  PowerShell; the writer's self-test under Windows PowerShell and pwsh.

## Log

- 2026-12-30: Created.
- 2026-12-30: Backlog -> Doing.
- 2026-12-30: Doing -> Done. An audit-seeder agent plants catalogued defects uncommitted in a throwaway worktree, and the findings writer states each auditor's caught of planted
