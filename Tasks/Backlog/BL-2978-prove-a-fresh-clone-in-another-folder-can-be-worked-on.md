---
id: BL-2978
title: Prove a fresh clone in another folder can be worked on
priority: High
assignee: Claude
pipeline: direct
depends-on: [BL-2975, BL-2976, BL-2977]
touches: [Documentation/Wiki/New-Computer.md, Documentation/Planning/Decisions/ADR-0231-the-repository-holds-everything-needed-to-work-on-surl.md]
requirement: none
created: 2026-12-23
completed:
---
# BL-2978 — Prove a fresh clone in another folder can be worked on

## Goal

A new clone from GitHub, in a folder with a different name and a space in its path, builds, passes the fast tests and runs the board scripts with nothing taken from the old checkout.

## Context

ADR-0231 decision 1 is intent until this is shown. Clone from GitHub, not from the local checkout, and delete only that clone afterwards. A second computer is a better proof, but it is Stewart's to supply; say in the Notes what a clone on the same computer cannot show, such as tools already installed.

## Acceptance criteria

- [ ] Notes give the clone's commit, the build result, the fast test totals, and the output of `Test-ComputerSetup.ps1`, `integrate-queue.ps1 selftest` and `task-board.ps1 status` in that clone.
- [ ] Every fault found is fixed or filed.
- [ ] ADR-0231 says decision 1 is proved, with the date and what was not covered.

## Notes

## Log

- 2026-12-23: Created.
