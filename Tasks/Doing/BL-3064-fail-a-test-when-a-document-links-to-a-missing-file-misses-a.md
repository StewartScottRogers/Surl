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
completed:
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

- [ ] Each of the links, index entries and names above is right, and the XMPP row says what the server does.
- [ ] A fast test fails for a relative link in a tracked document to a file that is not there, for an ADR missing from the index, and for a test named in `Documentation/Conformance` or `Documentation/Product` that does not exist. Each part was shown to fail on a planted fault. Task files and the upstream test data are left out.
- [ ] The test passes on Windows, Linux and macOS: file names are compared with their case.

## Notes

## Log

- 2026-12-28: Created.
- 2026-12-28: Backlog -> Doing.
