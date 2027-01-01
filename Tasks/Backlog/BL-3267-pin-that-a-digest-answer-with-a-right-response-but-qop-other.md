---
id: BL-3267
title: Pin that a Digest answer with a right response but qop other than auth is refused
priority: Low
assignee: Claude
pipeline: direct
depends-on: []
touches: [Foundation/Surl.Authentication.UnitTests/DigestAuthenticationMethodTests.cs]
requirement: none
created: 2027-01-01
completed:
---
# BL-3267 — Pin that a Digest answer with a right response but qop other than auth is refused

## Goal

A test fails when `DigestAnswer.cs` stops requiring `qop` to be `auth`.

## Context

Found while working BL-3243: removing `parameters["qop"] == "auth"` leaves all 1629 authentication tests passing. The "qop=auth-int" row changes `qop` after the response is computed, so it is refused for a wrong response. The "realm" row of `RecordedAnswer_OneParameterChanged_IsRefused` may have the same flaw; nobody has checked it.

## Acceptance criteria

- [ ] With the `qop` requirement removed from `DigestAnswer.cs`, an authentication test fails; with it restored, all pass.
- [ ] The Notes say whether the "realm" row of `RecordedAnswer_OneParameterChanged_IsRefused` fails when the rule it names is removed, and the row is fixed if it does not.
- [ ] `dotnet build` and the fast tests (`dotnet test --filter "TestCategory!=Integration"`) pass.

## Notes

## Log

- 2027-01-01: Created.
