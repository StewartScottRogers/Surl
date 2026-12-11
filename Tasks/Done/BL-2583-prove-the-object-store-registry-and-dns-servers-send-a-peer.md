---
id: BL-2583
title: Prove the object-store, registry and DNS servers send a peer no path, error text, user name or version (NFR-019: s3, az, gs, oci, dns)
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2576, BL-2578]
touches: [Protocols/FileTransfer/Surl.Extended.Protocol.S3.UnitTests/PeerDisclosureTests.cs, Protocols/FileTransfer/Surl.Extended.Protocol.AzureStorage.UnitTests/PeerDisclosureTests.cs, Protocols/FileTransfer/Surl.Extended.Protocol.GoogleCloudStorage.UnitTests/PeerDisclosureTests.cs, Protocols/FileTransfer/Surl.Extended.Protocol.OciRegistry.UnitTests/PeerDisclosureTests.cs, Protocols/Lookup/Surl.Extended.Protocol.DnsQuery.UnitTests/PeerDisclosureTests.cs]
requirement: NFR-019
created: 2026-12-10
completed: 2026-12-10
---
# BL-2583 — Prove the object-store, registry and DNS servers send a peer no path, error text, user name or version (NFR-019: s3, az, gs, oci, dns)

## Goal

The object-store, registry and DNS servers' tests prove no byte sent to a peer holds a planted path, error text, user name or version, other than Azure's `x-ms-version` constant.

## Context

Layer 2 of ADR-0207: for each scheme named in the title, a test class `PeerDisclosureTests` in the server's own `.UnitTests` project plants `PlantedPeerSecrets` values (a path, a user name, an exception message, a version string) behind the server's failure paths, drives them with the server's existing test doubles, and asserts the bytes sent to the peer contain none of them. ADR-0207 (`Documentation/Planning/Decisions/ADR-0207-the-cross-server-check-of-what-a-peer-may-learn.md`), NFR-019 in `Documentation/Product/Requirements.md`, ADR-0006 section 3 and Amendment 9. The planted values and the opt-in link are BL-2578's; the scheme's row is in `Application/Surl.Composition.UnitTests/PeerDisclosureCoverageTests.cs`, which BL-2578 seeds with this task's ID in `KnownGaps`.

## Acceptance criteria

- [x] Each of s3, az, abfs, abfss, gs, oci and dns has a `PeerDisclosureTests` class in its `.UnitTests` project that uses `PlantedPeerSecrets`.
- [x] Each class drives at least a failed login or refused command, a missing or unreadable object, an internal fault (an injected store or filesystem exception carrying the planted path, user name and message), and a limit refusal, and asserts every byte the peer receives is free of the planted values.
- [x] A server whose answer did contain a planted value is fixed in its own library, with the fix covered; a fix too big for this task is filed as a task, not absorbed.
- [x] The schemes' rows leave `KnownGaps` in `PeerDisclosureCoverageTests` and move to `Checked` naming these classes; the coverage tests pass.
- [x] Version numbers in a peer-bound byte are only those Amendment 9 decision 2 names, each from its constant; no other.
- [x] `dotnet build -warnaserror` is clean, and the fast tests of the touched projects pass with 100% line and branch coverage kept.

## Notes

## Log

- 2026-12-10: Created.
- 2026-12-10: Backlog -> Doing.
- 2026-12-10: Five PeerDisclosureTests classes added (s3, az, gs, oci, dns); no planted value reached a peer, so no fix task was needed. A fault the server does not answer leaves it as an exception to the listener with nothing sent.
- 2026-12-10: Doing -> Done. s3, az, abfs, abfss, gs, oci and dns have PeerDisclosureTests using PlantedPeerSecrets; no leak found
