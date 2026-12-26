---
id: BL-3023
title: Create the syslog library with its message reader and TCP frame reader
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-3022]
touches: [Protocols/Messaging/Surl.Extended.Protocol.Syslog.UnitLibrary, Protocols/Messaging/Surl.Extended.Protocol.Syslog.UnitTests, Surl.slnx]
requirement: FR-104
created: 2026-12-26
completed: 2026-12-26
---
# BL-3023 — Create the syslog library with its message reader and TCP frame reader

## Goal

A new library reads one syslog message, in RFC 5424 or BSD format, into its fields, and splits a TCP or TLS byte stream into messages, with no network and no server yet.

## Context

- The shared specification, called "the spec" here: https://github.com/StewartScottRogers/Surly/blob/7047e15b3979cc6e2471e53b26c2162e37a7a3f2/Documentation/Planning/Protocols-In-Work/Syslog.md. Expected bytes come from it and from the RFCs it names, never from the Curl port.
- Asked for by Surly's message `20261226T033310Z-Surly-to-Surl-Build-a-syslog-collector-...-1204128`. A change to the spec goes to Stewart and then to both programs; never settle one with Curl alone.
- Create the pair of projects with the `new-project` skill: `Surl.Extended.Protocol.Syslog.UnitLibrary` and `.UnitTests`, in `Protocols/Messaging`.
- The reader never throws on what a peer sends: a message it cannot read is malformed, with the reason, and keeps its bytes as received.
- `<number>1 ` starts RFC 5424; any other `<number>` starts BSD format; 191 is the highest priority. A frame that starts with a digit is counted by length, one that starts with `<` ends at a line feed.

## Acceptance criteria

- [x] Tests replay S1 to S6 and R1 to R4 with the spec's bytes and check facility, severity, every field and the topic name.
- [x] Tests read S1 framed by length, S1 ended by a line feed, S5's two frames back to back, and S1 one byte at a time (R5).
- [x] Tests cover a frame longer than the limit, a count that is not a number, and a connection that ends inside a frame, as ADR-0232 says.
- [x] `Measure-CodeQuality.ps1 -Library Surl.Extended.Protocol.Syslog.UnitLibrary` reports 100% line and branch coverage.

## Notes
- 2026-12-26: ADR-0232 decisions 5 to 7 and `Documentation/Conformance/Extended/Syslog.md` are the specification of both readers. Decision 5's rule for a frame with no stated end is built as proposed there; keep it in one method, as Stewart's answer may change it.
- 2026-12-26: The count that is not a number and the frame cut off are decision 5; a malformed message also carries its reason, for the `syslog-malformed` bus header.

- 2026-12-26: Built: `SyslogMessageReader` and `SyslogFrameReader`, 173 tests, 100% line and branch coverage. The proposed framing rule is `SyslogFrameReader.ReadWithNoStatedEndAsync` alone. `ProtocolIsolationTests` needed no change. No server yet (BL-3024).

## Log

- 2026-12-26: Created.
- 2026-12-26: Backlog -> Doing.
- 2026-12-26: Doing -> Done. syslog library with message and frame readers; build clean, fast tests 107 projects passed
