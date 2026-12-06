---
id: BL-2425
title: Cite the S3 tests that prove six rows and add the security-token and continuation-token tests
priority: Normal
assignee: Claude
pipeline: direct
depends-on: []
touches: [Protocols/FileTransfer/Surl.Extended.Protocol.S3.UnitTests, Foundation/Surl.Authentication.UnitTests, Documentation/Conformance/Extended/S3.md]
requirement: none
created: 2026-12-05
completed: 2026-12-05
---
# BL-2425 — Cite the S3 tests that prove six rows and add the security-token and continuation-token tests

## Goal

Seven `S3.md` rows cite tests that assert what they say.

## Context

Found by the matrix-assertion audit of 2026-12-05. Rules: add tests only and change no production code; if a new test fails, leave it out, change neither code nor row, and file a task naming the failure. A Curl-port live test is never proof (ADR-0083). Check each finding first.

1. **SigV4-SessionToken-1**: the cited test adds `X-Unsigned`, not `x-amz-security-token`. Add `AwsSigV4AuthenticationMethodTests.VerifyAsync_ASignedSecurityTokenHeader_IsAcceptedAndGrantsNothing` in `Foundation/Surl.Authentication.UnitTests` and cite it.
2. **Surl-Tls-1**: the cited test is an `https` one. Cite `CommandLineRunnerExtendedProtocolTests.RunAsync_S3WithoutACertificate_ExitsWithCertificateProblem`, `SurlServerCompositionTests.ComposeAsync_S3WithoutACertificate_FailsWithCertificateProblem`, `RunAsync_S3WithSelfSigned_ListensAtItsDefaultPort`, and the `s3` rows of `TlsApplicationProtocolsTests` and `TlsContractTests`. If no test covers S3 under TLS-SRP, say so in the row.
3. **Surl-Tls-2**: cite `SurlServerCompositionTests.ComposeAsync_S3WithS3Plaintext_ServesItPlainWithNoTlsSettingsAndWarns` and `CommandLineRunnerExtendedProtocolTests.RunAsync_S3WithS3PlaintextAndNoCertificate_ServesItPlainAndWarns`; drop the Curl-port test as proof.
4. **ListObjectsV2-7**: add `S3ListObjectsV2Tests.ServeAsync_ContinuationTokenAndStartAfter_TheTokenWins`.
5. **ErrorResponses-3**: also cite the tests asserting `BucketName` (`S3ProtocolServerTests.cs:167`) and `ArgumentName`/`ArgumentValue` (`S3ListObjectsV2Tests.cs:273-277`).
6. **Surl-Limits-4 and Surl-Limits-2**: cite `ServingEngineTests.ServeAsync_DefaultIdleTimeout_CancelsAnIdleExchangeAt120SecondsAndNotBefore` and `ServeAsync_DefaultMaxExchangeDuration_CancelsTheExchangeAt3600SecondsAndNotBefore` (as the OCI row does), and the part tests at `S3UploadPartTests.cs:196` and `:213`. If no test covers a completed object past `--max-filesize`, say so in the row.

## Acceptance criteria

- [x] The tests of items 1 and 4 exist, pass and are cited.
- [x] Surl-Tls-1, Surl-Tls-2, ErrorResponses-3, Surl-Limits-2 and Surl-Limits-4 cite tests that assert their claims, or say what is not asserted.
- [x] No production file changes.
- [x] `dotnet build` is clean and `dotnet test --filter "TestCategory!=Integration"` is green.

## Notes

## Log

- 2026-12-05: Created.
- 2026-12-05: Backlog -> Doing.
- 2026-12-05: Doing -> Done. Seven S3.md rows now cite tests that assert them; two tests added
