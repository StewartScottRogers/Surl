---
id: BL-2369
title: Make the MQTT5 resend-not-written-within-the-keep-alive test pass under a loaded run
priority: Normal
assignee: Claude
pipeline: direct
depends-on: []
touches: [Protocols/Messaging/Surl.Extended.Protocol.Mqtt5.UnitLibrary, Protocols/Messaging/Surl.Extended.Protocol.Mqtt5.UnitTests]
requirement: none
created: 2026-12-04
completed:
---
# BL-2369 — Make the MQTT5 resend-not-written-within-the-keep-alive test pass under a loaded run

## Goal

`Mqtt5BrokerTests.ServeAsync_DisconnectAfterRetainedWithAResendNotWrittenWithinTheKeepAlive_SendsDisconnect0x8D` passes every run, including on a loaded CI runner, because it no longer depends on timing.

## Context

On 2026-12-04 the Release workflow's "Publish win-arm64" job (run 47389575856, attempt 1, for PR #174 at commit 48cba9ef0) failed this one fast test after 30 s, while 513 other MQTT5 tests passed:

```
System.OperationCanceledException: The operation was canceled.
  at System.Threading.Channels.AsyncOperation`2.GetResult(Int16 token)
  at Mqtt5TestPipeConnection.ReadPacketAsync(CancellationToken) in Mqtt5TestPipeConnection.cs:line 34
  at Mqtt5BrokerTests.AssertNextPacketAsync(Mqtt5HeldPublishConnection connection, Byte[] expected)
     in Mqtt5BrokerTests.DisconnectAfterRetainedInF...
```

The expected packet never arrived within the 30 s limit, so the test is probably racing the broker's keep-alive timing on a slow runner. The rules are in CLAUDE.md: time comes from the injected `TimeProvider` (advance a fake one instead of waiting), no `Thread.Sleep`, and waits are on events, not fixed delays. If the broker misses a signal, fix the broker. Earlier fixes of the same kind: BL-2345, BL-2357 and BL-2365 (see Tasks/Done).

## Acceptance criteria

- [ ] Notes state the cause: what the test waited for, and why it didn't arrive on the loaded runner.
- [ ] The test passes 50 runs in a row while the rest of the MQTT5 tests run alongside it with CPU load, and Notes record the counts.
- [ ] The whole-solution build is clean and the fast tests are green.

## Notes

## Log

- 2026-12-04: Created.
- 2026-12-04: Backlog -> Doing. Claimed by a Claude subagent (coordinator session)
