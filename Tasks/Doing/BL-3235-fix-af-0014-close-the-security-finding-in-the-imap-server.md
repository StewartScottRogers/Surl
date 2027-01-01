---
id: BL-3235
title: Fix AF-0014: close the security finding in the IMAP server
priority: High
assignee: Claude
pipeline: direct
depends-on: []
touches: [Protocols/Mail/Surl.Protocol.Imap.UnitLibrary, Protocols/Mail/Surl.Protocol.Imap.UnitTests]
requirement: none
created: 2027-01-01
completed:
---
# BL-3235 — Fix AF-0014: close the security finding in the IMAP server

## Goal

What AF-0014 reports no longer happens.

## Context

Read AF-0014 in `Audit/Findings` of the local `audit` branch, which is not pushed while the security findings are unfixed. Do not copy its reproduction or attack detail into this file, a commit message or a pull request.

## Acceptance criteria

- [ ] A test named for the required behaviour fails without the fix and passes with it.
- [ ] The finding's reproduction gives its expected result.

## Notes

## Log

- 2027-01-01: Created.
- 2027-01-01: Backlog -> Doing.
