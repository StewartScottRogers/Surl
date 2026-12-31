---
id: BL-3163
title: Create the Audit findings folder and the audit branch
priority: High
assignee: Claude
pipeline: direct
depends-on: [BL-3159, BL-3164]
touches: [Audit/README.md, Audit/Findings, Audit/Audit.shproj, Audit/Audit.projitems, Surl.slnx, CLAUDE.md]
requirement: none
created: 2026-12-30
completed: 2026-12-30
---
# BL-3163 — Create the Audit findings folder and the audit branch

## Goal

`Audit/` exists with the finding format, and an `audit` branch on `origin` is ready to hold findings.

## Context

ADR-0243 gives the statuses and moves. Model: Curl's `Audit/Findings/README.md` and its finding template, and
`Audit/Audit.shproj` (all on `work/dark-factory`). Add the shared project to `Surl.slnx` as `Tasks/` is. In root
`CLAUDE.md` change only the "Repository layout" tree, adding the `Audit/` line.

No finding is seeded: when this was planned (2026-12-30) no verified open finding was known (ADR-0157's client
certificate gap was closed by BL-1466). Never copy a Curl finding.

Create the branch without force: `git push origin HEAD:refs/heads/audit` after committing. If it already exists,
leave it and say so in the Notes.

## Acceptance criteria

- [x] `Audit/Findings/README.md` states the file name `AF-####-<slug>.md`, every front-matter field, the statuses, the moves and how a finding closes.
- [x] `Audit/Findings/FINDING-TEMPLATE.md` has that front matter and Evidence, Reproduction and Log sections.
- [x] `Audit/README.md` states what exists now and marks the auditors and tools as not yet built.
- [x] `git ls-remote --heads origin audit` prints one line, and that branch holds `Audit/Findings/README.md` and no `AF-*.md` file.
- [x] `dotnet build` of `Surl.slnx` and the fast tests are green; `CLAUDE.md` differs only in the layout tree.

## Notes

- The `audit` branch did not exist; created without force at abea2c215 (`git push origin HEAD:refs/heads/audit`).
- The finding front matter follows ADR-0243 section 2, not Curl's (no `reproduction` or `duplicate-of` keys).

## Log

- 2026-12-30: Created.
- 2026-12-30: Waits for BL-3164 too (ADR-0243 decision 1), filed by BL-3159.
- 2026-12-30: Backlog -> Doing.
- 2026-12-30: Doing -> Done. Audit/ holds the finding format and origin has an audit branch
