---
id: BL-3064
title: Fail a test when a document links to a missing file, misses an ADR in the index or names a missing test
priority: High
assignee: Claude
pipeline: direct
depends-on: []
touches: [Documentation/Planning/Decisions, Documentation/Conformance, Documentation/Product/Requirements.md, Foundation/Surl.Protocol.Abstractions.UnitTests]
requirement: NFR-002
created: 2026-12-28
completed: 2026-12-28
---
# BL-3064 — Fail a test when a document links to a missing file, misses an ADR in the index or names a missing test

## Goal

Every link between the repository's documents works, every decision record is in the index, every test a requirement or matrix names exists, and a fast test keeps it so.

## Context

Found by the audit of 2026-12-28, by script:

- 12 links in 10 ADRs (0148, 0160, 0165, 0194, 0209, 0210, 0217, 0218, 0225, 0234) name an ADR file by a title it does not have. ADR-0217 and ADR-0218 have two each.
- `Documentation/Planning/Decisions/README.md` lacks ADR-0178, ADR-0203 and ADR-0228 by file name.
- Tests that do not exist by the name given: in `Extended/Grpc.md` (`ServerTlsSettingsTests.CreateAuthenticationOptions_Grpcs...`), `Extended/Stomp.md` (`ExtendedProtocolServersTests.Compose_ThisBuild_...`), `Extended/Xmpp.md` (`XmppStanzaRouterTests.AnswerAsync_DirectedOrSubscriptionPresence_IsDropped`), `CurlPort/Port-Board-Handoff.md` (`...OverLdapTests.WinLdap_`) and `Requirements.md` (`AiHelpTextTests.AdrTopicNames`, `SurlServerCompositionTests.AdditionalStores` and `.Seeds`, `SurlServerTests.CustomStores` and `.RandomSeed`). Some name a part of a test class's file name or a prefix on purpose; say so in a form the test can tell apart.
- `Extended/Xmpp.md`'s row Xmpp:Surl-Stanza-1 says directed presence is dropped, but `XmppStanzaRouterTests.Roster.cs` shows that it is delivered.

## Acceptance criteria

- [x] Each of the links, index entries and names above is right, and the XMPP row says what the server does.
- [x] A fast test fails for a relative link in a tracked document to a file that is not there, for an ADR missing from the index, and for a test named in `Documentation/Conformance` or `Documentation/Product` that does not exist. Each part was shown to fail on a planted fault. Task files and the upstream test data are left out.
- [x] The test passes on Windows, Linux and macOS: file names are compared with their case.

## Notes

- The checks are `RepositoryDocumentsTests` in `Foundation/Surl.Protocol.Abstractions.UnitTests`. Every Markdown file of the checkout is read, tracked or not. A link that climbs above the repository root (the README badge) is not checked.
- Also corrected: the four `CurlPort` family files named the old folder of their test classes, `McpServer.md`, `Memcached.md` and `DnsQuery.md` named tests wrongly, and `Grpc.md` said `grpcs` offers ALPN `h2` only.
- The third box waits for a CI run: only Windows was run here. Once CI passes on the three systems, tick it and move the task to Done.

## Log

- 2026-12-28: Created.
- 2026-12-28: Backlog -> Doing.
- 2026-12-28: Doing -> Blocked. Waiting for run:52303743353 (ci)
- 2026-12-28: Blocked -> Doing.
- 2026-12-28: Doing -> Done. Build and test passed on Windows, Linux and macOS in run 52303743353; its macOS upstream test cases job got no Mac and tests nothing this task changed
