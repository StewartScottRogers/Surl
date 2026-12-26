---
id: BL-3022
title: Decide how the syslog collector receives syslog and syslogs
priority: Normal
assignee: Claude
pipeline: docs
depends-on: []
touches: [Documentation/Planning/Decisions/ADR-0232-how-the-syslog-collector-receives-syslog-and-syslogs.md, Documentation/Planning/Decisions/README.md, Documentation/Conformance/Extended/Syslog.md, Documentation/Product/Requirements.md]
requirement: FR-104
created: 2026-12-26
completed: 2026-12-26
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

- [x] `ADR-0232` exists, marked "Decided by Claude under Stewart's delegation", answers every point in the Context with its RFC section, and is listed in the folder's `README.md`.
- [x] `Documentation/Conformance/Extended/Syslog.md` lists the server-side requirements and the spec's cases S1 to S6 and R1 to R5, each "covered by" a named task or "n/a: <reason>".
- [x] `Documentation/Product/Requirements.md` has a requirement for the syslog collector.
- [x] Any question about the spec is written in the Notes for the coordinator to send to Surly.

## Notes
- 2026-12-26: Decided in ADR-0232. Surly had not answered the framing proposal when it was written.
- 2026-12-26: Questions about the spec, to send as they are:
  1. "Framing, same gap as before: a count that starts with `0`, or digits followed by anything but a space, also states no end. Surl applies its proposed rule to it too: read to the next line feed or the end of the connection, publish to `syslog/malformed`, keep the connection open. Please include it in the question to Stewart."
  2. "Facilities 12 to 15 have numbers but no names in the spec. Surl publishes them as `syslog/12/<severity>` to `syslog/15/<severity>`. Should the spec name them, or say the number?"
  3. "To confirm, not blocking: a frame the sender cuts off (a `<` frame with no line feed, or fewer bytes than counted) is published to `syslog/malformed` with the bytes received."
  4. "To confirm, not blocking: the reason a message is malformed travels as the bus header `syslog-malformed` (an MQTT 5 user property); the payload is unchanged."
  5. "To confirm, not blocking: besides `delay` and `drop`, an `out-of-space` fault works on syslog, because the message bus applies it to every publish; `refuse-login` is refused as `error` is."

## Log

- 2026-12-26: Created.
- 2026-12-26: Backlog -> Doing.
- 2026-12-26: Doing -> Done. ADR-0232 decides the syslog collector; matrix and FR-104 written; build clean, fast tests 106 projects passed
