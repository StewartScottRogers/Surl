---
id: BL-2599
title: Remove peer-reachable exception text from the AMQP 0-9-1, message bus and LDAP code (PeerDisclosureSourceScan KnownHits)
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2577]
touches: [Protocols/Messaging/Surl.Extended.Protocol.Amqp0.UnitLibrary, Protocols/Messaging/Surl.MessageBus.UnitLibrary, Protocols/Messaging/Surl.Protocol.Ldap.UnitLibrary]
requirement: none
created: 2026-12-10
completed: 2026-12-11
---
# BL-2599 — Remove peer-reachable exception text from the AMQP 0-9-1, message bus and LDAP code (PeerDisclosureSourceScan KnownHits)

## Goal

None of the listed files can put exception text, an exception type or a stack trace into a byte sent to a peer, and the matching `KnownHits` rows of `PeerDisclosureSourceScanTests` are gone.

## Context

BL-2577 (ADR-0207 layer 1, NFR-019) found catch-variable uses of Message, GetType() and the like in: Amqp0BrokerConnection (.Channels, .Publishing: channel and connection close text), Amqp0ExchangeFiles, MessageBusFiles, LdapDirectory and LdapDirectoryFile. Each is either a real peer-bound write (fix: send a fixed surl-authored text and log the exception to the operator through the IExchangeLog) or goes only to the operator, such as a startup load error or a rethrow (fix: keep the text out of the scanned form, for example by wrapping with a fixed message, or by routing it through the log). The scan has no semantic model, so a hit on surl's own exception type, whose message surl wrote, is still resolved by one of those two rewrites. See `Foundation/Surl.Protocol.Abstractions.UnitTests/PeerDisclosureSourceScanTests.cs`.

## Acceptance criteria

- [x] Each of the files above is decided: no peer-bound write holds exception text, type or stack trace, shown by a test in the library's .UnitTests that plants an exception message and checks the bytes the peer receives.
- [x] The rows of KnownHits naming this task are removed and PeerDisclosureSourceScanTests passes.
- [x] `dotnet build -warnaserror` is clean and the library's fast tests pass, coverage unchanged at 100%.

## Notes

Decided per site, no allow-list. Peer-bound: Amqp0BrokerConnection.Channels and .Publishing wrote close text from Exception.Message; both Amqp0 exceptions now carry a surl-authored ReplyText that the close frames use. Operator-only: Amqp0ExchangeFiles, MessageBusFiles, LdapDirectory and LdapDirectoryFile only fed the startup load error, the operator-log storage-failure note, or a seed refusal to the seeding caller; they now return the Exception or pass it to a named factory (Because, SeedRefusal), so no catch variable member is read. Tests: the AMQP exchange-file and bus-file write-failure tests assert the planted message is absent from the bytes the peer receives. Measure-CodeQuality.ps1 for Amqp0, MessageBus and Ldap: 0 failing members each.

## Log

- 2026-12-10: Created.
- 2026-12-10: Backlog -> Doing.
- 2026-12-11: Doing -> Done. AMQP 0-9-1, message bus and LDAP no longer read exception text in catch blocks; peer close text is surl-authored (ReplyText); KnownHits BL-2599 rows removed
