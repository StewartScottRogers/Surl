---
id: BL-2768
title: Add the WebSocket subprotocol option
priority: Low
assignee: Claude
pipeline: feature
depends-on: [BL-2765, BL-2766, BL-2767]
touches: [Application/Surl.Cli.UnitLibrary/CommandLineOptions.cs, Application/Surl.Cli.UnitLibrary/SurlCommandLine.cs, Application/Surl.Cli.UnitLibrary/CLAUDE.md, Application/Surl.Cli.UnitTests/WsSubprotocolOptionTests.cs, Application/Surl.Composition.UnitLibrary/ProtocolServerRegistrations.cs, Application/Surl.Composition.UnitLibrary/ComposedProtocolServices.cs, Application/Surl.Composition.UnitLibrary/SurlServerComposition.UnderTheLock.cs, Application/Surl.Composition.UnitLibrary/CLAUDE.md]
requirement: none
created: 2026-12-11
completed: 2026-12-12
---
# BL-2768 — Add the WebSocket subprotocol option

## Goal

`surl --ws-subprotocol graphql-transport-ws ws://127.0.0.1:8080/` (in ADR-0225's final name and grammar) serves that subprotocol. Several may be offered, and the event sources ADR-0225 decides are wired in.

## Context

Source: `Z:\repos\Surly\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`, item 21. ADR-0225 (BL-2763) fixes the name, grammar, its relation to `--ws-echo`, and the refusals. BL-2765 to BL-2767 built the handlers. The Ws registration receives the configured handlers. If ADR-0225 connects STOMP to the message bus, the composition passes the shared bus here.

## Acceptance criteria

- [x] `WsSubprotocolOptionTests` covers each subprotocol name, repeats, an unknown name, and a conflict with `--ws-echo` as ADR-0225 decides, with exit codes and texts.
- [x] A composition test with the fake listener factory opens `ws://` with `Sec-WebSocket-Protocol: v12.stomp` and gets `CONNECTED`. If ADR-0225 shares the bus, it also sees a message published on `stomp://` arrive.
- [x] `AiHelpFactsTests` and `AiHelpTextTests` pass, and both `CLAUDE.md` files name the option.
- [x] `dotnet build -warnaserror` is clean, the fast tests pass, and both libraries stay at 100% line and branch coverage.

## Notes

ADR-0225 decision 3: `--ws-subprotocol <name>` (repeatable; `graphql-transport-ws`, `wamp.2.json`, `v12.stomp`; other values a usage error naming the three; only with `ws`/`wss`) and `--ws-subprotocol-required` (needs one `--ws-subprotocol`). It may be given beside `--ws-echo` (no conflict: the chosen subprotocol wins, echo is the fallback). Composition builds the `WebSocketSubprotocolSet` and passes the shared `MessageBus` (creating it when only this option needs it); each publish and subscribe goes through `TopicAccessPolicy`. Plugs in by explicit registration, no switch on a name.

## Log

- 2026-12-11: Created.
- 2026-12-12: Backlog -> Doing.
- 2026-12-12: Built the option: `--ws-subprotocol <name>` (repeatable) and `--ws-subprotocol-required`, `WebSocketSubprotocolOptionReader` (Cli) and `WebSocketSubprotocolComposition` (Composition). Refusals exit 2: unknown name (names the three), `--ws-subprotocol` without a ws/wss listen URL, required without a subprotocol. The composition test sees a message published on the shared bus (the same bus `stomp://` uses, through `SeedPublishAsync`) arrive at a `v12.stomp` WebSocket subscriber, not through a second `stomp://` listener. Cli and Composition measured at 100% line and branch.
- 2026-12-12: Doing -> Done. surl --ws-subprotocol <name> (repeatable) and --ws-subprotocol-required compose graphql-transport-ws, wamp.2.json and v12.stomp over the shared bus into the ws server
