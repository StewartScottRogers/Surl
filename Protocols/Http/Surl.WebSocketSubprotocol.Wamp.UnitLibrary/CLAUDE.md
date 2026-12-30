# Surl.WebSocketSubprotocol.Wamp.UnitLibrary

The `wamp.2.json` WebSocket subprotocol, server end, as a WAMP Basic Profile broker, as
[ADR-0225](../../../Documentation/Planning/Decisions/ADR-0225-the-websocket-server-speaks-a-subprotocol.md)
decides it (decision 4, and its Log entry for BL-2766, which says where it follows the WAMP text over the ADR's first text).
It plugs into the WebSocket server through the seam in `Surl.WebSocket` (`IWebSocketSubprotocol`); `Surl.Composition`'s
`WebSocketSubprotocolComposition` composes it when `--ws-subprotocol wamp.2.json` is given.

- `WampSubprotocol` - the one public type; its name is `wamp.2.json`, it holds the shared `MessageBus` and the seeded
  `IIdentifierRandom` the session, subscription and publication ids come from.
- `WampSession` - one connection: `HELLO` -> `WELCOME`, `SUBSCRIBE` -> `SUBSCRIBED` then an `EVENT` per bus message,
  `UNSUBSCRIBE`, `PUBLISH` (-> `PUBLISHED` when acknowledged), `GOODBYE` -> `GOODBYE`, `CALL`/`REGISTER`/`UNREGISTER` -> `ERROR`,
  anything else `ABORT` and a close. Bus messages are queued and sent by the session's own task, each after its
  `SUBSCRIBED` and never after its `UNSUBSCRIBED`; every message in or out is published as a `WebSocketSubprotocolEvent`
  (`ReceivedMessage`, and `SentMessage` only for a message the connection took whole, BL-2962), an `AUTHENTICATE` signature as `"****"`.
- `WampMessageReader`, `WampMessage` (and its records), `WampMessages`, `WampMessageTypes`, `WampUris`, `WampEventPayloads`,
  `WampRedactor` - internal helpers. `WampEventPayloads` says how a publication is held on the bus.

References `Surl.Protocol.Abstractions.UnitLibrary`, `Surl.MessageBus.UnitLibrary` and `Surl.WebSocket.UnitLibrary` only (its
row in ADR-0002's table and `ProtocolIsolationTests`), never another subprotocol library or a protocol server. Its tests are
written from the WAMP Basic Profile text (wamp-proto.org), never from a client's output, and drive a session with a recording
sender; no network.

Bus files (BL-2955): a publication the bus took saves it (`MessageBus.SaveChangesAsync`, never cancelled)
before `PUBLISHED`; `StorageFailed` is noted and the session goes on.

Exchange naming (BL-3000, ADR-0124 decision 1): the session's bus connection is made with the upgrade's exchange
(`context.ExchangeId`, `ListenUrl`, `Scheme`), so every bus change a `PUBLISH` makes names it.
