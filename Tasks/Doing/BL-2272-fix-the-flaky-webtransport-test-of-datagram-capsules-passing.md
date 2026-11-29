---
id: BL-2272
title: Fix the flaky WebTransport test of DATAGRAM capsules passing --max-filesize closing the session
priority: Normal
assignee: Claude
pipeline: feature
depends-on: []
touches: [Protocols/Http/Surl.Extended.Protocol.WebTransport.UnitLibrary, Protocols/Http/Surl.Extended.Protocol.WebTransport.UnitTests]
requirement: none
created: 2026-11-29
completed:
---
# BL-2272 — Fix the flaky WebTransport test of DATAGRAM capsules passing --max-filesize closing the session

## Goal

`WebTransportSessionTests.ServeAsync_DatagramCapsulesPassMaxFilesize_CloseTheSessionWithCode1ThenFin` passes on every run, and still fails if the server does not send FIN after the close capsule.

## Context

- Seen while verifying BL-2239 on 2026-11-29: the test failed once in the full fast run
  (`dotnet test --no-build --filter "TestCategory!=Integration"`) at
  `Assert.IsTrue(client.StreamSent(0).Fin)` (line 574 of
  `Protocols/Http/Surl.Extended.Protocol.WebTransport.UnitTests/WebTransportSessionTests.cs`,
  "Expected condition to be true. actual: false"), then passed three immediate reruns of
  that project alone (276/276). CI runs it on three platforms, so it can block the shift merge.
- The test came with BL-2208 (Done). Behaviour: ADR-0117 decision 8.
- The cause is not confirmed. Likely, from reading the test: its wait (line 570) is
  `Fin || Response(0).Body.Count >= 8`, and the echo plus the close capsule is longer than
  8 bytes, so the wait can end once the body has arrived and before the FIN has. It could
  also be a real ordering defect in the server (`WebTransportSession.cs`,
  `WebTransportConnectStreamWriter.cs`). Establish which before changing anything.

## Acceptance criteria

- [ ] `## Notes` states the cause, and how it was shown (test wait or server ordering).
- [ ] If the server is at fault, a unit test that fails deterministically before the fix covers it and passes after; if only the test is at fault, no production code changes.
- [ ] The named test cannot reach its assertions before the state they check has arrived, and still asserts the echoed bytes, the close capsule, the FIN and the `--max-filesize` note.
- [ ] The other tests in `WebTransportSessionTests*.cs` with the same early-ending wait are fixed too, or `## Notes` says why each is safe.
- [ ] `dotnet test Protocols/Http/Surl.Extended.Protocol.WebTransport.UnitTests --filter "TestCategory!=Integration"` passes 20 runs in a row.
- [ ] `dotnet build Protocols/Http/Surl.Extended.Protocol.WebTransport.UnitTests -warnaserror` is clean.

## Notes

## Log

- 2026-11-29: Created.
- 2026-11-29: Backlog -> Doing.
