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
completed: 2027-01-01
---
# BL-3234 — Fix AF-0013: close the security finding in the DTLS library

## Goal

What AF-0013 reports no longer happens.

## Context

Read AF-0013 in `Audit/Findings` of the local `audit` branch, which is not pushed while the security findings are unfixed. Do not copy its reproduction or attack detail into this file, a commit message or a pull request.

## Acceptance criteria

- [x] A test named for the required behaviour fails without the fix and passes with it.
- [x] The finding's reproduction gives its expected result.

## Notes

- The DTLS client certificate check now requires client authentication in the extended key usage when the certificate carries that extension (ADR-0010 section 5); refused with `unknown_ca` (ADR-0087 decision 10).
- The reproduction was run against a Release build of the library in a scratch output folder.

## Log

- 2027-01-01: Created.
- 2027-01-01: Backlog -> Doing.
- 2027-01-01: Doing -> Done. DTLS client certificates must allow client authentication when they carry an extended key usage
