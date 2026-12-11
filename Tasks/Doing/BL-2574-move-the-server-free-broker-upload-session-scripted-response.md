---
id: BL-2574
title: Move the server-free broker, upload, session, scripted-response, Telnet and XMPP store tests to Composition.Stores.UnitTests
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2572]
touches: [Application/Surl.Composition.UnitTests/Amqp0ExchangeStoreTests.cs, Application/Surl.Composition.UnitTests/AzureStagedUploadStoreTests.cs, Application/Surl.Composition.UnitTests/GcsStagedUploadStoreTests.cs, Application/Surl.Composition.UnitTests/KafkaBrokerStoreTests.cs, Application/Surl.Composition.UnitTests/Mqtt5SessionStoreTests.cs, Application/Surl.Composition.UnitTests/OciStoreTests.cs, Application/Surl.Composition.UnitTests/S3UploadStoreTests.cs, Application/Surl.Composition.UnitTests/ScriptedResponseStoreTests.cs, Application/Surl.Composition.UnitTests/TelnetScriptStoreTests.cs, Application/Surl.Composition.UnitTests/XmppAccountStoreTests.cs, Application/Surl.Composition.UnitTests/ComposedControlTargetStoreOperationsTests.cs, Application/Surl.Composition.Stores.UnitTests/TestStoreInstance.cs]
requirement: none
created: 2026-12-10
completed:
---
# BL-2574 — Move the server-free broker, upload, session, scripted-response, Telnet and XMPP store tests to Composition.Stores.UnitTests

## Goal

The tests of the AMQP 0-9-1, Kafka, MQTT 5, staged-upload (S3, Azure, GCS, OCI), scripted-response, Telnet-script and XMPP store registrations that need no server start live in Surl.Composition.Stores.UnitTests, and each of those files left in Composition.UnitTests starts a server.

## Context

Remainder of BL-2572 (ADR-0206), which moved the core-store, account, content, mail, bus, zone, directory and keyspace tests. Read BL-2572's Notes first: `TestStoreInstance` builds the core stores, event stream, fault plan, and optionally proxy accounts, TLS-SRP accounts, zones, directory and keyspace, with no server. The remaining files register stores built from composed protocol servers (`Amqp0Broker`, `KafkaBroker`, `Mqtt5Broker`, S3/Azure/GCS/OCI servers, the scripted-response, Telnet-script and XMPP books), configured from the command line (`--seed`, listen URLs). Move the tests that only read, reset, snapshot, restore or describe the registration; build the broker or book directly (no `SurlServerComposition`) and extend `TestStoreInstance` with the extra registrations. Leave tests that exchange bytes over `FakeListenerFactory` or parse a command line. `ComposedControlTargetStoreOperationsTests` belongs to the control target in Composition and is probably all server-bound; confirm and leave it.

Coverage caveat: `Measure-CodeQuality.ps1` merges per line by the maximum branch count of any one test project, not the union. A line whose branches are covered half by Stores tests and half by Composition tests reports half covered, so keep both arms of a branch in one project (BL-2572 moved a list-key `read_key` test back to Stores for that reason).

## Acceptance criteria

- [ ] Every test of these registrations that needs no server start is in Surl.Composition.Stores.UnitTests; each file left in Composition.UnitTests starts a server.
- [ ] Composition.UnitTests plus Composition.Stores.UnitTests passed counts are unchanged from the start, except deliberately split or added tests, listed in Notes.
- [ ] `dotnet build Surl.slnx -warnaserror` is clean and the Composition and Stores fast tests pass.
- [ ] `Measure-CodeQuality.ps1 -Library @('Surl.Composition.Stores.UnitLibrary','Surl.Composition.UnitLibrary')` shows 0 failing members.
- [ ] `ProtocolIsolationTests` pass.

## Notes

## Log

- 2026-12-10: Created.
- 2026-12-10: Backlog -> Doing.
