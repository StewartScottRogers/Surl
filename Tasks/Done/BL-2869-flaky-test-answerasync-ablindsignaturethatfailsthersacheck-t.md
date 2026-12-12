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
completed: 2026-12-12
---
# BL-2869 — Flaky test: AnswerAsync_ABlindSignatureThatFailsTheRsaCheck throws CryptographicException invalid input from BlindRsaClient.BlindEncoded

## Goal

`AnswerAsync_ABlindSignatureThatFailsTheRsaCheck_Is500WithTheFixedTextIssuanceFailed` passes every run.

## Context

The test failed about one run in three across lanes on 2026-12-12. BL-2679 fixed it in its own commit, c0ab6a28d.

## Acceptance criteria

- [x] The test's keys no longer change between runs, and the test passes 50 runs in a row. Done by BL-2679 in c0ab6a28d: the broken test key's modulus had the factor 3, a fresh `RSA.Create` key each run sometimes shared it with the encoded message, and the test keys are now built from fixed primes. BL-2679's lane ran the test 50 times in a row with no failure.

## Notes

- 2026-12-12 (coordinator): covered by BL-2679 (c0ab6a28d); no production change was needed, because the failure came from how the test built its key, not from `BlindRsaClient`.

## Log

- 2026-12-12: Created.

Observed by the BL-2837 lane: fails about 1 run in 3 (random blinding factor reaching BlindRsaClient.BlindEncoded line 107 'invalid input', via PrivacyPassTokenRequester.BeginIssuance). Seed the random source in the test, or retry an unusable factor if RFC 9474 says so.
- 2026-12-12: Backlog -> Doing.
- 2026-12-12: Doing -> Done. covered by BL-2679 (c0ab6a28d)
