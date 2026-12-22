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
completed:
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

- [ ] Notes name the cause, with evidence that reproduces it.
- [ ] A unit test with no network pins what happens to a PUBLISH received just before the server stops.
- [ ] The conformance test named in Context passes 50 times in a row against a published surl.

## Notes

## Log

- 2026-12-22: Created.
- 2026-12-22: Backlog -> Doing.
