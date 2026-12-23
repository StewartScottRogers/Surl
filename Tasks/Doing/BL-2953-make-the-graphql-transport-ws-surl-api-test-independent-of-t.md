---
id: BL-2953
title: Make the graphql-transport-ws Surl.Api test independent of the real 10-second clock
priority: High
assignee: Claude
pipeline: feature
depends-on: []
touches: [Application/Surl.Api.UnitTests/SurlServerTests.WebSocket.cs, Protocols/Http/Surl.Protocol.Ws.UnitLibrary/WebSocketExchange.cs, Protocols/Http/Surl.Protocol.Ws.UnitTests/WsSubprotocolSessionTests.cs]
requirement: none
created: 2026-12-22
completed:
---
# BL-2953 — Make the graphql-transport-ws Surl.Api test independent of the real 10-second clock

## Goal

`WebSocketSubprotocols_GraphqlTransportWs_AcknowledgesTheInitAndAnswersASubscribeWithNext` gives the same answer however slow the machine is, and it is known whether the server itself can miss an early `connection_init`.

## Context

It failed once on 2026-12-22 in CI run 51183725444, attempt 1, job "Build and test (windows-latest)", commit d58d22283:
1 failed, 749 passed. surl wrote its 101 at 22:32:02 and then, 10 s later, closed with "Connection initialisation timeout",
although all the client's bytes were in memory before the server started. No change in that commit touches this code.

Not reproduced: 8 of 8 runs of the test alone, and 4 of 4 runs of the whole Surl.Api.UnitTests project at once with
`DOTNET_PROCESSOR_COUNT=2`. Unproven suspicion: the runner's thread pool was starved for 10 s while other tests in the project
ran hand-built QUIC and tunnel handshakes, and the session's `initialisationTimer` runs on the real clock. A race in
`WebSocketExchange` that loses frames read with the request head is the other possibility and must be ruled out, because that
would be a server defect.

## Acceptance criteria

- [ ] Notes say whether `WebSocketExchange` can leave an already received first message unread until the timer fires, with the evidence.
- [ ] The test's timeout runs on a clock the test controls, so real elapsed time cannot fail it.
- [ ] A unit test with no network pins that a `connection_init` received together with the request head is acknowledged.

## Notes

## Log

- 2026-12-22: Created.
- 2026-12-22: Backlog -> Doing.
