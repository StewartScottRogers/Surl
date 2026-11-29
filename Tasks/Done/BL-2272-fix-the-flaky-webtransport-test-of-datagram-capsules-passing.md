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
completed: 2026-11-29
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

- [x] `## Notes` states the cause, and how it was shown (test wait or server ordering).
- [x] If the server is at fault, a unit test that fails deterministically before the fix covers it and passes after; if only the test is at fault, no production code changes.
- [x] The named test cannot reach its assertions before the state they check has arrived, and still asserts the echoed bytes, the close capsule, the FIN and the `--max-filesize` note.
- [x] The other tests in `WebTransportSessionTests*.cs` with the same early-ending wait are fixed too, or `## Notes` says why each is safe.
- [x] `dotnet test Protocols/Http/Surl.Extended.Protocol.WebTransport.UnitTests --filter "TestCategory!=Integration"` passes 20 runs in a row.
- [x] `dotnet build Protocols/Http/Surl.Extended.Protocol.WebTransport.UnitTests -warnaserror` is clean.

## Notes

**Cause: the test's wait; the server is not at fault.** The wait was `Fin || Body.Count >= 8`.
The first echo is 4 body bytes and the close capsule 33 more, so the wait could end once the
close capsule had arrived and before the FIN, which
`WebTransportSession.WriteCloseThenFinAsync` writes next, in a second write (ADR-0117
decision 8 orders it that way).

Shown on 2026-11-29 with temporary edits to the server, all removed (no production change):

1. A 500 ms delay between the capsule and the FIN: the old test failed every time it was run
   (once) at `Assert.IsTrue(client.StreamSent(0).Fin)`, line 574, the reported failure.
2. Same delay, wait changed to `client.StreamSent(0).Fin`: passed.
3. FIN write removed: the fixed test failed, `TaskCanceledException` from `UntilAsync` after
   its 30 s patience.

Waiting for the FIN alone is enough: the QUIC server sends a connection's frames first in,
first out, so everything written before the FIN has arrived with it.

**Other waits in `WebTransportSessionTests*.cs` that name two conditions with `||`; each is safe**,
because the branch that holds under correct behaviour implies everything asserted after it, and
the other branch holds only when the server is wrong, where an assertion then fails:

| Test | Why safe |
| --- | --- |
| `ServeAsync_StreamPayloadAndADatagramCapsuleTogether...` | Correct: stream 0's FIN and stream 4's reset, both asserted state. `Body.Count == 4` needs the capsule wrongly echoed: the close capsule alone is 33 bytes in one write. |
| `ServeAsync_MaxFilesizeZero_EchoesDatagramCapsules...` | Correct: `Body.Count >= 8` is both whole echoes. Stream 0 never gets a FIN. |
| `ServeAsync_MaxFilesizeZero_ReceivesStreamPayloadAndDatagrams...` | Correct: stream 4's FIN follows its data, then the DATAGRAM arrives. Stream 0 never gets a FIN. |
| `ServeStreamAsync_PayloadPastTheInitialDataWindowWithMaxFilesizeZero...` (two waits) | Correct: the data length and body length asserted. `HasEnded(0)` never holds. |

The `&&` waits name each state they assert, or one written after it (`STOP_SENDING` follows the
reset of the same stream).

Delivered in the session without the `/feature` agents: a one-line test change with no design
decision, so no ADR.

Verified: solution build `-warnaserror` clean, `dotnet format --verify-no-changes` clean, fast
tests 31517 passed, 3 skipped, 0 failed; the WebTransport tests passed 20 runs in a row
(276/276, `--no-build` after one build).

## Log

- 2026-11-29: Created.
- 2026-11-29: Backlog -> Doing.
- 2026-11-29: Doing -> Done. The DATAGRAM-capsule --max-filesize test waits for the FIN, so it no longer fails when the FIN arrives after the close capsule
