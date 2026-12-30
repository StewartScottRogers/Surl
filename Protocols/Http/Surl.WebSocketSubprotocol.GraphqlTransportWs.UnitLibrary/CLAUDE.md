# Surl.WebSocketSubprotocol.GraphqlTransportWs.UnitLibrary

The `graphql-transport-ws` WebSocket subprotocol, server end, as
[ADR-0225](../../../Documentation/Planning/Decisions/ADR-0225-the-websocket-server-speaks-a-subprotocol.md)
decides it (decision 4, and its Log entry for BL-2765, which says where it follows graphql-ws's
`PROTOCOL.md` over the ADR's first text). It plugs into the WebSocket server through the seam in
`Surl.WebSocket` (`IWebSocketSubprotocol`); `Surl.Composition`'s `WebSocketSubprotocolComposition` composes it
when `--ws-subprotocol graphql-transport-ws` is given.

- `GraphqlTransportWsSubprotocol` - the one public type; its name is `graphql-transport-ws`, it holds
  the shared `MessageBus` and the `connection_init` wait (5 seconds on the injected clock unless given).
- `GraphqlTransportWsSession` - one connection: `connection_init` -> `connection_ack`, `ping` -> `pong`,
  `subscribe` (a `subscription` document streams the bus topic named by `operationName`, `graphql` when
  none; a `query` or `mutation` answers the topic's retained message then `complete`), `complete`.
  Closes `4400`, `4401`, `4408`, `4409`, `4429` through `IWebSocketMessageSender.Close`. Bus messages
  are queued and sent by the session's own task; every message in or out is published as a
  `WebSocketSubprotocolEvent` (`ReceivedMessage`, and `SentMessage` only for a message the connection took whole, BL-2962), a `connection_init` payload as `"****"`.
- `GraphqlTransportWsMessageReader`, `GraphqlTransportWsMessages`, `GraphqlTransportWsRedactor`,
  `GraphqlOperationKind`, `GraphqlTransportWsCloseCodes` - internal helpers.

References `Surl.Protocol.Abstractions.UnitLibrary`, `Surl.MessageBus.UnitLibrary` and
`Surl.WebSocket.UnitLibrary` only (its row in ADR-0002's table and `ProtocolIsolationTests`), never another
subprotocol library or a protocol server. Its tests are written from `PROTOCOL.md`, never from a client's
output, and drive a session with a recording sender and a manual clock; no network.

Exchange naming (BL-3000, ADR-0124 decision 1): the session's bus connection is made with the upgrade's exchange
(`context.ExchangeId`, `ListenUrl`, `Scheme`), so the one bus change a session can make, dropping an expired retained message a
`query` or `mutation` reads, names it. The subprotocol publishes nothing.
