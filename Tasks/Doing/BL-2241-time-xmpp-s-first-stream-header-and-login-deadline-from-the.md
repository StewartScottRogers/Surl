---
id: BL-2241
title: Time XMPP's first stream header and login deadline from the first head clock
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2245]
touches: [Protocols/Messaging/Surl.Extended.Protocol.Xmpp.UnitLibrary, Protocols/Messaging/Surl.Extended.Protocol.Xmpp.UnitTests]
requirement: NFR-012
created: 2026-11-29
completed:
---
# BL-2241 — Time XMPP's first stream header and login deadline from the first head clock

## Goal

The XMPP server's first stream header has only the time the first head clock has left, and its login deadline of twice the head timeout counts from that clock's start.

## Context

ADR-0006 Amendment 6 (`Documentation/Planning/Decisions/ADR-0006-hardening-for-internet-facing-use.md`). A first head is timed with `context.GetFirstHeadTimeLeft()`, later ones with `Limits.HeadTimeout`. Keep any existing clamp for timer delays, applied to the time left.

Stand-in: with a short `--head-timeout`, the drop time is exact on the injected `TimeProvider`. No new store, event or fault.

Start in `Protocols/Messaging/Surl.Extended.Protocol.Xmpp.UnitLibrary/XmppServerConnection.cs`: the login deadline in the constructor (lines 78-82), the first header read (line 168) and `ReadHeaderWithinHeadTimeoutAsync` (lines 209-216). That method with `upgradeFirst: false` reads both the first header and the one after `<success/>` (line 194), so the two need to be told apart. The login deadline becomes the time left plus T, which is 2T from the clock's start; an infinite head timeout stays infinite and is not added to. The headers after `<proceed/>` and `<success/>` keep T (ADR-0114), and the upgrade after `<proceed/>` stays inside its head clock. Tests: `XmppServerTests.cs`, `XmppServerStartTlsTests.cs`; the project's `ManualTimeProvider` does not override `GetTimestamp` yet.

## Acceptance criteria

- [ ] A test with a start S old (S < T) shows an incomplete first stream header still open one tick before T - S and answered at T - S as a head timeout is today.
- [ ] A test shows the headers after `<proceed/>` and after `<success/>` still get T.
- [ ] A test pins the login deadline at 2T - S after `ServeAsync` starts: no `policy-violation` one tick before it, `policy-violation` at it.
- [ ] With a `null` start the existing head-timeout and login-deadline tests pass unchanged, and a test shows an infinite head timeout never fires with a start set.
- [ ] `dotnet build` is clean, `dotnet test --filter "TestCategory!=Integration"` is green with no new test needing `TestCategory=Integration`, and `Measure-CodeQuality.ps1 -Library Surl.Extended.Protocol.Xmpp.UnitLibrary` shows 100% line and branch coverage and no method past complexity 10.
- [ ] The XML docs, and the project's README and `CLAUDE.md` where present, say what the head clock covers; every test clock used with the start timestamp overrides `GetTimestamp` and `TimestampFrequency` so they move with its timers.

## Notes

## Log

- 2026-11-29: Created.
- 2026-11-29: Backlog -> Doing.
