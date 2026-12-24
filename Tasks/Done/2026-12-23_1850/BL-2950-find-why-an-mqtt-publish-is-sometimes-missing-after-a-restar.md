---
id: BL-2950
title: Find why an MQTT publish is sometimes missing after a restart over the data directory
priority: Normal
assignee: Claude
pipeline: feature
depends-on: []
touches: [Conformance/Surl.Conformance.UnitTests/UpstreamCurlSharesTopicsAcrossSurlListenersTests.cs, Protocols/Messaging/Surl.Protocol.Mqtt.UnitLibrary, Protocols/Messaging/Surl.Protocol.Mqtt.UnitTests]
requirement: none
created: 2026-12-22
completed: 2026-12-22
---
# BL-2950 — Find why an MQTT publish is sometimes missing after a restart over the data directory

## Goal

A message upstream curl published over MQTT before surl stopped is always there after surl restarts over the same data directory, or the test stops assuming so for a stated reason.

## Context

`PublishOnOneListener_RestartOverTheDataDirectory_SubscribeOnAnother_SubscriberReceivesWhatTheRecordingHolds` failed
on 2026-12-22 in Release run 51123205361, attempt 1, job "Conformance against the published win-arm64", commit
58d54e8b5: 1 failed, 789 passed. Both curl runs exited 0, but the subscriber's output had a different number of bytes
than the recording (line 79). The same job passed on 7b12eb48d, and no commit between the two changes MQTT code.

It also failed on 2026-11-12, and BL-1089 closed it as a load flake because it passed when run alone.

Unproven suspicion: curl publishes at QoS 0, gets no acknowledgement and exits, and the test stops surl at once. If the
stop can cut the connection before surl has read, stored or saved the PUBLISH, the message is lost. A stand-in for tests
must be deterministic, so losing bytes already received would be a server defect, not only a test race.

## Acceptance criteria

- [x] Notes name the cause, with evidence that reproduces it.
- [x] A unit test with no network pins what happens to a PUBLISH received just before the server stops.
- [x] The conformance test named in Context passes 50 times in a row against a published surl.

## Notes

**Cause (proven).** On Windows the test stops a published surl with `Process.Kill`
(`PublishedSurlProcess.StopAsync`), which lets the process run nothing more. curl publishes at QoS 0 and
exits without any answer, so surl may not yet have read or written the PUBLISH when it is killed. The
failing job was a Windows published one. Reproduced with a published win-x64 surl at master's code and the
pinned upstream curl 8.21.0: publish, then kill at once, lost the message 4 times in 200 (curl exited 0
every time); publish, wait for `.surl/bus/retained`, then kill, lost it 0 times in 200.

**Not a server defect in this failure.** A graceful stop (Ctrl+C, SIGTERM, `Surl.Api`) lets an accepted
exchange run for the 5 s grace period, and no server can act after a kill. So the conformance test now
waits until the message is on disk before stopping surl.

**A second, real defect found and fixed.** When the grace period ran out, the MQTT server passed the
cancelled exchange token to `MessageBus.SaveChangesAsync`, so a publish already received and published
was never written. It now saves with `CancellationToken.None`; `PublishAtShutdownTests` (QoS 0 and 1)
failed before the change. The same pattern in the MQTT 5 and AMQP servers is BL-2951. No change outside
`touches` but the task files.

**Results.** Conformance test 50 of 50 against a published win-x64 surl (one publish, reused). Mqtt
library: line 1251/1251, branch 480/480, no failing member.

## Log

- 2026-12-22: Created.
- 2026-12-22: Backlog -> Doing.
- 2026-12-22: Doing -> Done. The restart test waits for the publish to be on disk before surl is killed, and the MQTT server writes a received publish even when shutdown cancels the exchange
