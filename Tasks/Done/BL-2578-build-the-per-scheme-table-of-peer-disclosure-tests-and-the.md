---
id: BL-2578
title: Build the per-scheme table of peer-disclosure tests and the planted-secrets values (NFR-019, ADR-0207 layer 2)
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2576]
touches: [Application/Surl.Composition.UnitTests/PeerDisclosureCoverageTests.cs, Foundation/Surl.Protocol.Abstractions.UnitTests/PlantedPeerSecrets.cs, Directory.Build.targets]
requirement: NFR-019
created: 2026-12-10
completed: 2026-12-10
---
# BL-2578 — Build the per-scheme table of peer-disclosure tests and the planted-secrets values (NFR-019, ADR-0207 layer 2)

## Goal

A test in `Surl.Composition.UnitTests` fails for every registered scheme that has no row naming its peer-disclosure test classes, its reason to need none, or the task that adds them, and the shared planted values those classes use exist.

## Context

Layer 2 of ADR-0207, modelled on `Application/Surl.Composition.UnitTests/LimitRefusalWriteDeadlineCoverageTests.cs` (NFR-017). ADR-0207 (`Documentation/Planning/Decisions/ADR-0207-the-cross-server-check-of-what-a-peer-may-learn.md`), NFR-019 in `Documentation/Product/Requirements.md`, ADR-0006 section 3 and Amendment 9. Planted values live in one file, `Foundation/Surl.Protocol.Abstractions.UnitTests/PlantedPeerSecrets.cs`, compiled into a test project that sets `UsesPlantedPeerSecrets` to true through a `Directory.Build.targets` item (a link, not a project reference, so test projects stay independent).

## Acceptance criteria

- [x] `PlantedPeerSecrets` holds a Windows path, a POSIX path, a user name, an exception message, a version string, and `ContainsAny(bytes)`, which finds each in raw, UTF-8 and UTF-16 bytes; it is platform-neutral and unit tested.
- [x] `Directory.Build.targets` (created if missing) links the file into a `.UnitTests` project that sets `UsesPlantedPeerSecrets`, and into no other.
- [x] `PeerDisclosureCoverageTests` has `Checked`, `NothingToSend` and `KnownGaps` tables like NFR-017's, every scheme of `ProtocolServerRegistrations.Original` and `ExtendedProtocolServers.Registrations` is in exactly one row, and the four tests NFR-017's has are repeated (every registered scheme has a row; every row names a registered scheme once; every named class exists; every gap names a task on the board).
- [x] A fifth test requires each class named in `Checked` to mention `PlantedPeerSecrets` in its source, so a class cannot be named without using the planted values.
- [x] `KnownGaps` is seeded with BL-2579 (http, https, ws, wss, rtsp, HTTP proxy), BL-2580 (ftp, ftps, smtp, smtps, imap, imaps, pop3, pop3s, dict, gopher, gophers, tftp, smb, smbs, scp, sftp), BL-2581 (ldap, ldaps, mqtt, mqtts, socks4, socks4a, socks5, socks5h, telnet), BL-2582 (amqp, amqps, amqp1, amqp1s, kafka, kafkas, mqtt5, mqtt5s, mqtt5+ws, nats, natss, stomp, stomps, xmpp, xmpps, redis, rediss), BL-2585 (grpc, grpcs, signalr, signalrs, socketio, socketios, mcp, mcps, webtransport, coap, coaps) and BL-2583 (s3, az, abfs, abfss, gs, oci, dns); `mcp+stdio` is in `NothingToSend` (standard input and output, not a peer). The actual schemes are read from the registrations, and a scheme missing from this list fails the test until given a row.
- [x] `dotnet build -warnaserror` is clean and the fast tests of both projects pass with 100% coverage kept.

## Notes

PlantedPeerSecrets (namespace Surl.PeerDisclosure) compiles natively in Surl.Protocol.Abstractions.UnitTests, so the Directory.Build.targets link skips that project and links into any other .UnitTests project that sets UsesPlantedPeerSecrets (none yet; BL-2579 onward set it). The two http proxy servers are served under the http/https schemes, so they sit in the BL-2579 row. No production library changed, so the coverage gate is untouched; both test projects pass.

## Log

- 2026-12-10: Created.
- 2026-12-10: Backlog -> Doing.
- 2026-12-10: Doing -> Done. PeerDisclosureCoverageTests table (every scheme in a row), PlantedPeerSecrets and its Directory.Build.targets link built
