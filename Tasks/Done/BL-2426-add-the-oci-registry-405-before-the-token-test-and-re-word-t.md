---
id: BL-2426
title: Add the OCI registry 405-before-the-token test and re-word the token refusal-delay row
priority: Low
assignee: Claude
pipeline: direct
depends-on: []
touches: [Protocols/FileTransfer/Surl.Extended.Protocol.OciRegistry.UnitTests, Documentation/Conformance/Extended/OciRegistry.md]
requirement: none
created: 2026-12-05
completed: 2026-12-06
---
# BL-2426 — Add the OCI registry 405-before-the-token test and re-word the token refusal-delay row

## Goal

OCI Surl-Errors-2 and Token-Request-2 claim only what their tests assert.

## Context

Found by the matrix-assertion audit of 2026-12-05. Rules: add tests only and change no production code; if a new test fails, leave it out, change neither code nor row, and file a task naming the failure.

1. **Surl-Errors-2** "both judged before the token": the harness adds a token to every ` /v2/` request (`OciRegistryServerHarness.cs:398`, `SendsTokens` default true), so the 405 tests run with a token. Add `OciAccessCheckTests.CheckAsync_PostManifestWithoutAToken_Returns405BeforeTheToken` (`SendsTokens = false`, `POST /v2/library/alpine/manifests/latest`: `405 UNSUPPORTED`, `Allow: GET, HEAD, PUT, DELETE`, no `WWW-Authenticate`) and the same for `POST /v2/`.
2. **Token-Request-2** "after the failed-login delay": the delay is the authentication policy's. Re-word to "after the policy's refusal delay (Surl.Authentication)".

## Acceptance criteria

- [x] The tokenless 405 tests exist, pass and are cited in Surl-Errors-2.
- [x] Token-Request-2 attributes the delay to the policy.
- [x] No production file changes.
- [x] `dotnet build` is clean and `dotnet test --filter "TestCategory!=Integration"` is green.

## Notes

## Log

- 2026-12-05: Created.
- 2026-12-05: Backlog -> Doing.
- 2026-12-06: Doing -> Done. Tokenless 405 tests added and cited in Surl-Errors-2; Token-Request-2 attributes the delay to the policy
