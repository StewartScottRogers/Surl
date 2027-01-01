---
id: BL-3236
title: Fix AF-0015: close the security finding in the mail servers' line logging
priority: High
assignee: Claude
pipeline: direct
depends-on: []
touches: [Protocols/Mail]
requirement: none
created: 2027-01-01
completed:
---
# BL-3236 — Fix AF-0015: close the security finding in the mail servers' line logging

## Goal

What AF-0015 reports no longer happens.

## Context

Read AF-0015 in `Audit/Findings` of the local `audit` branch, which is not pushed while the security findings are unfixed. Do not copy its reproduction or attack detail into this file, a commit message or a pull request.

## Acceptance criteria

- [ ] A test named for the required behaviour fails without the fix and passes with it.
- [ ] The finding's reproduction gives its expected result.

## Notes

## Log

- 2027-01-01: Created.
- 2027-01-01: Backlog -> Doing.
