---
id: BL-2904
title: Serve /queue/ destinations over v12.stomp from the bus queues
priority: Low
assignee: Claude
pipeline: feature
depends-on: [BL-2767]
touches: [Protocols/Http/Surl.WebSocketSubprotocol.Stomp.UnitLibrary, Protocols/Http/Surl.WebSocketSubprotocol.Stomp.UnitTests]
requirement: none
created: 2026-12-12
completed: 2026-12-12
---
# BL-2904 — Serve /queue/ destinations over v12.stomp from the bus queues

## Goal

A `v12.stomp` client can `SUBSCRIBE` to and `SEND` to `/queue/<name>` and share the bus queue with the `stomp://` and AMQP servers, instead of getting `ERROR` `Queue destinations are not served`.

## Context

BL-2767 built `v12.stomp` (`Surl.WebSocketSubprotocol.Stomp.UnitLibrary`) for `/topic/` destinations only: ADR-0225 decision 4 names the topic mapping, and queue consumers need delivery tags, ACK/NACK settlement and requeue on unsubscribe. The `stomp://` server's routing (`Protocols/Messaging/Surl.Extended.Protocol.Stomp.UnitLibrary/StompServerConnection.Routing.cs`) shows how: the queue is declared durable after the `$queue/<q>` access check, consumers start after the SUBSCRIBE's RECEIPT, `client` settles cumulatively and `client-individual` singly, NACK requeues. Judged by STOMP 1.2 "SUBSCRIBE", "ACK", "NACK", never by a client's output.

## Acceptance criteria

- [x] `SEND` to `/queue/<q>` puts the message on the bus queue and `SUBSCRIBE` to it gets each message as `MESSAGE` once the `RECEIPT` is out (tests).
- [x] `ack:client` and `ack:client-individual` settle as the `stomp://` server does, and `NACK` requeues; ending a subscription puts its unacknowledged messages back (tests).
- [x] A queue message sent over `v12.stomp` is received through `stomp://` and the reverse (a test on the shared bus).
- [x] The library stays at 100% line and branch coverage, `dotnet build -warnaserror` is clean and the fast tests pass.

## Notes

## Log

- 2026-12-12: Created.
- 2026-12-12: Backlog -> Doing.
- 2026-12-12: Built: queue SEND, SUBSCRIBE (consumer started after the RECEIPT), ACK/NACK (cumulative and individual, also in transactions), requeue on UNSUBSCRIBE and close. StompQueueTests added; a Surl.Composition test has a stomp:// client send to a v12.stomp subscriber. Library measured 100% line and branch (Measure-CodeQuality.ps1), CA1502 ok. ADR-0225 Log updated.
- 2026-12-12: Doing -> Done. Built and measured: v12.stomp serves /queue/ from the bus queues, 100% line and branch
