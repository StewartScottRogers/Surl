---
id: BL-2869
title: Flaky test: AnswerAsync_ABlindSignatureThatFailsTheRsaCheck throws CryptographicException invalid input from BlindRsaClient.BlindEncoded
priority: Normal
assignee: Claude
pipeline: direct
depends-on: []
touches: [Cryptography/Surl.Cryptography.BlindRsa.UnitLibrary/BlindRsaClient.cs, Protocols/Http/Surl.Protocol.Http.UnitTests/HttpRequestAnswererTests.cs]
requirement: none
created: 2026-12-12
completed:
---
# BL-2869 — Flaky test: AnswerAsync_ABlindSignatureThatFailsTheRsaCheck throws CryptographicException invalid input from BlindRsaClient.BlindEncoded

## Goal

<!-- One sentence: the observable outcome once this task is done. -->

## Context

<!-- Why this matters, and where to start: requirement IDs, ADRs, projects, files, upstream curl links with the curl version. -->

## Acceptance criteria

- [ ] <!-- A statement someone else can check from the repository without asking a question. -->

## Notes

## Log

- 2026-12-12: Created.

Observed by the BL-2837 lane: fails about 1 run in 3 (random blinding factor reaching BlindRsaClient.BlindEncoded line 107 'invalid input', via PrivacyPassTokenRequester.BeginIssuance). Seed the random source in the test, or retry an unusable factor if RFC 9474 says so.
