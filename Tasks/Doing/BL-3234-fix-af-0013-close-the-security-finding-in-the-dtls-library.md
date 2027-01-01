---
id: BL-3234
title: Fix AF-0013: close the security finding in the DTLS library
priority: High
assignee: Claude
pipeline: direct
depends-on: []
touches: [Cryptography/Surl.Dtls.UnitLibrary, Cryptography/Surl.Dtls.UnitTests]
requirement: none
created: 2027-01-01
completed:
---
# BL-3234 — Fix AF-0013: close the security finding in the DTLS library

## Goal

What AF-0013 reports no longer happens.

## Context

Read AF-0013 in `Audit/Findings` of the local `audit` branch, which is not pushed while the security findings are unfixed. Do not copy its reproduction or attack detail into this file, a commit message or a pull request.

## Acceptance criteria

- [ ] A test named for the required behaviour fails without the fix and passes with it.
- [ ] The finding's reproduction gives its expected result.

## Notes

## Log

- 2027-01-01: Created.
- 2027-01-01: Backlog -> Doing.
