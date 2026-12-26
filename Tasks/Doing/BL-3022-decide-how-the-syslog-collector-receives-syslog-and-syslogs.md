---
id: BL-3022
title: Decide how the syslog collector receives syslog and syslogs
priority: Normal
assignee: Claude
pipeline: docs
depends-on: []
touches: [Documentation/Planning/Decisions/ADR-0232-how-the-syslog-collector-receives-syslog-and-syslogs.md, Documentation/Planning/Decisions/README.md, Documentation/Conformance/Extended/Syslog.md, Documentation/Product/Requirements.md]
requirement: none
created: 2026-12-26
completed:
---
# BL-3022 — Decide how the syslog collector receives syslog and syslogs

## Goal

An ADR decides how `surl syslog://` and `syslogs://` receive syslog messages, and a requirement matrix traces each decision to the task that builds it.

## Context

- The shared specification, called "the spec" here: https://github.com/StewartScottRogers/Surly/blob/7047e15b3979cc6e2471e53b26c2162e37a7a3f2/Documentation/Planning/Protocols-In-Work/Syslog.md. Expected bytes come from it and from the RFCs it names, never from the Curl port.
- Asked for by Surly's message `20261226T033310Z-Surly-to-Surl-Build-a-syslog-collector-...-1204128`. A change to the spec goes to Stewart and then to both programs; never settle one with Curl alone.
- Standards: RFC 5424 (message), RFC 5426 (UDP), RFC 6587 (TCP), RFC 5425 (TLS), and RFC 3164 for the older BSD format.
- Follow ADR-0092 (the DNS server, two transports on one port), ADR-0083 (extended servers) and ADR-0100 (shared stores). ADR-0083 covers schemes the Curl port adds; say how this one, asked for before the port has it, fits.
- Decide what the spec leaves open: the limits (ADR-0006), what a message's exchange publishes on the event stream, how a UDP datagram is one exchange, the `-v` line, which `--fault` stages apply, and how names map onto the bus topic for MQTT, AMQP, Kafka, NATS and STOMP subscribers.
- Known gap in the spec: it does not say where a TCP or TLS frame that starts with neither a digit nor `<` ends. Surl has proposed reading to the next line feed, publishing it to `syslog/malformed` and keeping the connection open. Check Surly's answer before the ADR states a rule. Look for the same kind of gap in a count that is not a valid length, and in a `<` frame cut off by the end of the connection.
- Decide how `logger` (util-linux) and rsyslog are used as live clients in `Integration` tests, and on which CI runner.

## Acceptance criteria

- [ ] `ADR-0232` exists, marked "Decided by Claude under Stewart's delegation", answers every point in the Context with its RFC section, and is listed in the folder's `README.md`.
- [ ] `Documentation/Conformance/Extended/Syslog.md` lists the server-side requirements and the spec's cases S1 to S6 and R1 to R5, each "covered by" a named task or "n/a: <reason>".
- [ ] `Documentation/Product/Requirements.md` has a requirement for the syslog collector.
- [ ] Any question about the spec is written in the Notes for the coordinator to send to Surly.

## Notes

## Log

- 2026-12-26: Created.
- 2026-12-26: Backlog -> Doing.
