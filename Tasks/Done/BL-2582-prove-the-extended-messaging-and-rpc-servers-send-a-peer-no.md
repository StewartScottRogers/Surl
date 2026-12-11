---
id: BL-2582
title: Prove the extended messaging servers and Redis send a peer no path, error text, user name or version (NFR-019: amqp, amqp1, kafka, mqtt5, nats, stomp, xmpp, redis)
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2576, BL-2578]
touches: [Protocols/Messaging/Surl.Extended.Protocol.Amqp0.UnitTests/PeerDisclosureTests.cs,Protocols/Messaging/Surl.Extended.Protocol.Amqp1.UnitTests/PeerDisclosureTests.cs,Protocols/Messaging/Surl.Extended.Protocol.Kafka.UnitTests/PeerDisclosureTests.cs,Protocols/Messaging/Surl.Extended.Protocol.Mqtt5.UnitTests/PeerDisclosureTests.cs,Protocols/Messaging/Surl.Extended.Protocol.Nats.UnitTests/PeerDisclosureTests.cs,Protocols/Messaging/Surl.Extended.Protocol.Stomp.UnitTests/PeerDisclosureTests.cs,Protocols/Messaging/Surl.Extended.Protocol.Xmpp.UnitTests/PeerDisclosureTests.cs,Protocols/DataStore/Surl.Extended.Protocol.Redis.UnitTests/PeerDisclosureTests.cs]
requirement: NFR-019
created: 2026-12-10
completed: 2026-12-10
---
# BL-2582 — Prove the extended messaging servers and Redis send a peer no path, error text, user name or version (NFR-019: amqp, amqp1, kafka, mqtt5, nats, stomp, xmpp, redis)

## Goal

The extended messaging servers' and Redis's tests prove no byte sent to a peer holds a planted path, error text, user name or version, other than the NATS `INFO` and Redis `HELLO` constants Amendment 9 names.

## Context

Layer 2 of ADR-0207: for each scheme named in the title, a test class `PeerDisclosureTests` in the server's own `.UnitTests` project plants `PlantedPeerSecrets` values (a path, a user name, an exception message, a version string) behind the server's failure paths, drives them with the server's existing test doubles, and asserts the bytes sent to the peer contain none of them. ADR-0207 (`Documentation/Planning/Decisions/ADR-0207-the-cross-server-check-of-what-a-peer-may-learn.md`), NFR-019 in `Documentation/Product/Requirements.md`, ADR-0006 section 3 and Amendment 9. The planted values and the opt-in link are BL-2578's; the scheme's row is in `Application/Surl.Composition.UnitTests/PeerDisclosureCoverageTests.cs`, which BL-2578 seeds with this task's ID in `KnownGaps`.

## Acceptance criteria

- [x] Each of amqp, amqps, amqp1, amqp1s, kafka, kafkas, mqtt5, mqtt5s, mqtt5+ws, nats, natss, stomp, stomps, xmpp, xmpps, redis and rediss has a `PeerDisclosureTests` class in its `.UnitTests` project that uses `PlantedPeerSecrets`.
- [x] Each class drives at least a failed login or refused command, a missing or unreadable object, an internal fault (an injected store or filesystem exception carrying the planted path, user name and message), and a limit refusal, and asserts every byte the peer receives is free of the planted values.
- [x] A server whose answer did contain a planted value is fixed in its own library, with the fix covered; a fix too big for this task is filed as a task, not absorbed.
- [x] The schemes' rows leave `KnownGaps` in `PeerDisclosureCoverageTests` and move to `Checked` naming these classes; the coverage tests pass.
- [x] Version numbers in a peer-bound byte are only those Amendment 9 decision 2 names, each from its constant; no other.
- [x] `dotnet build -warnaserror` is clean, and the fast tests of the touched projects pass with 100% line and branch coverage kept.

## Notes

## Log

- 2026-12-10: Created.
- 2026-12-10: Backlog -> Doing.
- 2026-12-10: Doing -> Done. Eight PeerDisclosureTests classes prove no planted value reaches a peer; 17 schemes Checked
