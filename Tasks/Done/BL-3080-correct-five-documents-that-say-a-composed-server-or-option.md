---
id: BL-3080
title: Correct five documents that say a composed server or option is not wired up
priority: Low
assignee: Claude
pipeline: docs
depends-on: []
touches: [Documentation/Wiki/Glossary.md, Protocols/Messaging/Surl.Extended.Protocol.Stomp.UnitLibrary/CLAUDE.md, Protocols/Lookup/Surl.Extended.Protocol.DnsQuery.UnitLibrary/CLAUDE.md, Protocols/DataStore/Surl.Extended.Protocol.Memcached.UnitLibrary/CLAUDE.md, Protocols/Http/Surl.WebSocketSubprotocol.Wamp.UnitLibrary/CLAUDE.md, Protocols/Http/Surl.WebSocketSubprotocol.GraphqlTransportWs.UnitLibrary/CLAUDE.md]
requirement: none
created: 2026-12-30
completed: 2026-12-30
---
# BL-3080 — Correct five documents that say a composed server or option is not wired up

## Goal

The glossary and five library documents say what `surl` composes, as the code does.

## Context

An audit on 2026-12-30 found these, all verified against `Application/Surl.Composition.UnitLibrary`:

1. `Documentation/Wiki/Glossary.md`, "message bus": says `mqtt5`, `amqp`, `amqp1`, `kafka` and `redis` are not registered.
   `ExtendedProtocolServers.cs` registers them. The entry's list of registered schemes is out of date too.
2. The STOMP library's `CLAUDE.md`: says `surl` does not serve `stomp` or `stomps` until BL-533. Both are registered.
3. The DnsQuery library's `CLAUDE.md`: says nothing composes Oblivious DoH. `--odoh-target` and `--odoh-proxy` do
   (`ObliviousDohComposition`).
4. The Memcached library's `CLAUDE.md`: says no host seeds, reads or lists items until BL-3048. `Surl.Api`
   (`SurlServer.MemcachedItems`), `surl-mcp` (`memcached_items`) and the store operations do.
5. The WAMP and GraphqlTransportWs libraries' `CLAUDE.md`: say they are not registered until BL-2768.
   `WebSocketSubprotocolComposition.cs` registers both.

## Acceptance criteria

- [x] The glossary's "message bus" entry matches the schemes `ExtendedProtocolServers.cs` registers.
- [x] The STOMP library's `CLAUDE.md` says `surl` serves `stomp` and `stomps`.
- [x] The DnsQuery library's `CLAUDE.md` says `--odoh-target` and `--odoh-proxy` compose Oblivious DoH.
- [x] The Memcached library's `CLAUDE.md` says how hosts seed, read and list items.
- [x] The WAMP and GraphqlTransportWs libraries' `CLAUDE.md` say the subprotocols are composed.
- [x] The fast tests pass.

## Notes

The glossary entry also said only MQTT reads retained messages; MQTT 5.0 and `graphql-transport-ws` read them too, so it
now says so. `BusConnection.Subscribe`'s `includeRetained` comment still says no protocol but MQTT asks; left as is
(a `.cs` file, outside this task's `touches`).

## Log

- 2026-12-30: Created.
- 2026-12-30: Backlog -> Doing.
- 2026-12-30: Doing -> Done. The glossary and five library CLAUDE.md files say what surl composes
