---
id: BL-2808
title: Find why a Surl.Api server with --allow-plaintext-auth hangs at dispose on a ManualTimeProvider
priority: Normal
assignee: Claude
pipeline: direct
depends-on: [BL-2629]
touches: [Application/Surl.Api, Application/Surl.Api.UnitTests]
requirement: none
created: 2026-12-11
completed: 2026-12-11
---
# BL-2808 — Find why a Surl.Api server with --allow-plaintext-auth hangs at dispose on a ManualTimeProvider

## Goal

A `Surl.Api` server started with `--allow-plaintext-auth` on a `ManualTimeProvider` disposes promptly. The OAuth 2.0 test can then exercise the expired-token `401` with `WWW-Authenticate: Bearer error="invalid_token"` through `Surl.Api`.

## Context

The BL-2629 lane (09b719aa5) wrote `SurlServerTests.OAuth2.cs`. That test runs a client credentials token, then a fetch, then lets the `ManualTimeProvider` move past the token lifetime, then tries again. With `--allow-plaintext-auth`, the test hung at server dispose. Without it, the plain-http listener refuses the expired token with `403` instead of `401`. So the `invalid_token` challenge is not exercised through `Surl.Api` today.

A hang at dispose is a stand-in defect: a test suite that uses a fake clock must be able to stop the server. Start from `SurlServer.DisposeAsync` and what `--allow-plaintext-auth` adds. Look for anything waiting on a timer that the manual clock never advances, such as a connection idle timeout, a drain delay or a keep-alive. Fix the cause. Do not loosen the test.

## Acceptance criteria

- [x] There is a test that reproduces the hang: a `Surl.Api` server with `--allow-plaintext-auth` on a `ManualTimeProvider`, a request, then dispose. It has a `[Timeout]`, and it fails before the fix.
- [x] Dispose finishes without advancing the manual clock, and the cause is named in the task Notes.
- [x] `SurlServerTests.OAuth2.cs` uses `--allow-plaintext-auth`. It asserts the expired token gets `401` with `Bearer` and `error="invalid_token"`.
- [x] Every library touched stays at 100% line and branch coverage.

## Notes

Cause (outside Surl.Api, in `Surl.Core.UnitLibrary`): `ServingEngine` shuts down by waiting `shutdownGracePeriod` (5 s) for the in-flight exchanges, measured on the injected `TimeProvider` (`InFlightExchanges.WaitForAllAsync`), and only then cancels them. With `--allow-plaintext-auth` a refused login (a wrong or expired token) is answered after the 1 s refusal delay, also on the injected clock, so an exchange is parked on a timer a `ManualTimeProvider` never fires. Dispose then waits for a grace period that never ends. Without the switch the plain-http refusal is undelayed, so nothing hung.

Fix: `InFlightExchanges.WaitForAllAsync` now ends the grace period at the first of the injected clock and the system clock, so a stopped server gives up on parked exchanges after 5 s real time with the manual clock untouched. Test: `SurlServerTests.PlaintextAuthDispose.cs` (`[Timeout]`, hung before the fix) and `InFlightExchangesTests`.

`SurlServerTests.OAuth2.cs` now sets `AllowPlaintextAuthentication`; the expired token waits out the refusal delay on the manual clock (`WaitForTimerAsync` then `Advance(1 s)`), and gets `401` with `WWW-Authenticate: Bearer ... error="invalid_token"`.

## Log

- 2026-12-11: Created.
- 2026-12-11: Backlog -> Doing.
- 2026-12-11: Doing -> Done. Cause in Surl.Core InFlightExchanges (grace period on the injected clock); fixed, OAuth2 test asserts 401 invalid_token
