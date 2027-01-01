---
id: BL-3265
title: Pin that SMTP STARTTLS forgets the login verdict and the mail transaction
priority: Low
assignee: Claude
pipeline: direct
depends-on: []
touches: [Protocols/Mail/Surl.Protocol.Smtp.UnitTests/SmtpStartTlsTests.cs]
requirement: none
created: 2027-01-01
completed:
---
# BL-3265 — Pin that SMTP STARTTLS forgets the login verdict and the mail transaction

## Goal

A test fails when `StartSessionOver` in `SmtpSession.cs` stops clearing `mailLoginVerdict`, and another when it stops clearing `transaction`.

## Context

Found while working BL-3240: removing either line leaves all 333 SMTP tests passing. `TransactionBeforeStartTls_IsForgotten` misses the second because it sends `EHLO` again, which also clears the transaction.

## Acceptance criteria

- [ ] With `mailLoginVerdict = null;` removed from `StartSessionOver`, an SMTP test fails; with it restored, all pass.
- [ ] With `transaction = null;` removed from `StartSessionOver`, an SMTP test fails; with it restored, all pass.
- [ ] `dotnet build` and the fast tests (`dotnet test --filter "TestCategory!=Integration"`) pass.

## Notes

## Log

- 2027-01-01: Created.
