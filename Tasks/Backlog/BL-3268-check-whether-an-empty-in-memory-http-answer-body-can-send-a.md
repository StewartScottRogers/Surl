---
id: BL-3268
title: Check whether an empty in-memory HTTP answer body can send an empty TLS record
priority: Low
assignee: Claude
pipeline: direct
depends-on: []
touches: [Protocols/Http/Surl.HttpServing.UnitLibrary, Protocols/Http/Surl.HttpServing.UnitTests]
requirement: none
created: 2027-01-01
completed:
---
# BL-3268 — Check whether an empty in-memory HTTP answer body can send an empty TLS record

## Goal

Over TLS, no HTTP answer surl sends contains an application-data record with no data.

## Context

Noted while fixing BL-3250 (audit finding AF-0017): `Http1AnswerWriter` still writes an empty in-memory `HttpAnswerBody.Bytes` body if given one, which over TLS would be the same empty record and could make curl drop a kept-alive connection. Not checked whether any server gives it one.

## Acceptance criteria

- [ ] A test writes an answer with an empty in-memory body and fails if the destination receives an empty write.
- [ ] `dotnet build` and the fast tests pass.

## Notes

## Log

- 2027-01-01: Created.
