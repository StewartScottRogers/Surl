---
id: BL-2564
title: Final check of the project split and lift the freeze
priority: Normal
assignee: Claude
pipeline: docs
depends-on: [BL-2557, BL-2561, BL-2563]
touches: [Documentation/Wiki/Glossary.md, Documentation/Planning/Decisions, Tasks/Freeze.md]
requirement: none
created: 2026-12-10
completed:
---
# BL-2564 — Final check of the project split and lift the freeze

## Goal

The split is verified end to end, its effect is measured and recorded, the glossary names the new projects, and the freeze file is empty.

## Context

Plan D1 (section 3) and section 4 (expected gain: simulated capacity 6.94 to about 8.06, ceiling 8.38). Rebuild the measurement scripts from BL-2550 (committed PowerShell, no Python). Depends on C6 (BL-2557), C8 (BL-2561) and C10 (BL-2563).

## Acceptance criteria

- [ ] Full `Measure-CodeQuality.ps1` shows 100% line and branch coverage everywhere, CRAP 30 or under and complexity 10 or under.
- [ ] CI is green on Windows, Linux and macOS for the final commit.
- [ ] The capacity simulation and collision blame are rerun on the next 200 tasks, and the numbers are recorded as an amendment to the C0 ADR (BL-2551).
- [ ] `Documentation/Wiki/Glossary.md` names the new projects.
- [ ] `Tasks/Freeze.md` holds no frozen path.

## Notes

Not a freeze task; it lifts any remaining freeze. Tell Stewart the numbers afterwards.

## Log

- 2026-12-10: Created.
- 2026-12-10: Backlog -> Deferred. Waiting for Stewart's go on the project split plan
- 2026-12-10: Deferred -> Backlog. M1 (BL-2550) decided the splits go ahead as planned
- 2026-12-10: Backlog -> Doing.
