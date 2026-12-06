---
id: BL-2410
title: Re-state NFR-015 to NFR-017 and FR-035 in Requirements.md from the code
priority: Normal
assignee: Claude
pipeline: docs
depends-on: []
touches: [Documentation/Product/Requirements.md]
requirement: NFR-015
created: 2026-12-05
completed: 2026-12-05
---
# BL-2410 — Re-state NFR-015 to NFR-017 and FR-035 in Requirements.md from the code

## Goal

Requirements.md says nothing about NFR-015, NFR-016, NFR-017 and FR-035 that the code
and the board contradict.

## Context

Found by the 2026-12-05 align-and-document audit. Read each source before editing.

- `Documentation/Product/Requirements.md:150` (NFR-015) says "Draft [waits on the open
  packet of the Socket.IO server ... (BL-2304), and on a test of 0 for the gRPC, Kafka
  request-frame and MQTT 5 WebSocket paths (BL-2305)". Both tasks are Done
  (`Tasks/Done/2026-12-02_2240/BL-2304-*.md`, `Tasks/Done/2026-12-02_0758/BL-2305-*.md`,
  completed 2026-12-02); BL-2304's log says maxPayload is advertised as 2147483647 at
  `--max-message` 0 (ADR-0120 amendment 3). Confirm that in
  `Protocols/Http/Surl.Extended.Protocol.SocketIo.UnitLibrary/EngineIoOpenPacket.cs` and
  its callers, and in the tests, before stating it.
- `Requirements.md:151` (NFR-016) says "Draft [waits on a test of 0 for the HTTP/1 proxy
  body and the MQTT 5 packet reader (BL-2305)". BL-2305 is Done; its log says tests now
  hold 0 for Kafka, MQTT 5 and the HTTP proxy. Name those tests and restate the status.
- `Requirements.md:152` (NFR-017) says "Known gaps, each with a task: the MCP servers
  (BL-2318)". BL-2318 is Done; `Application/Surl.Composition.UnitTests/
  LimitRefusalWriteDeadlineCoverageTests.cs:43` lists `mcp`/`mcps` under
  `McpLimitRefusalDeadlineTests` (exists in `Protocols/Http/
  Surl.Extended.Protocol.McpServer.UnitTests`) and `KnownGaps` (line ~68) is empty. Remove
  the gap sentence, add `McpLimitRefusalDeadlineTests` (MCP) to the per-server list.
- `Requirements.md:72` (FR-035) says "one of 21 topics (the 19 `--help` categories plus
  `exit-codes` and `listen-urls`)". `Application/Surl.Cli.UnitTests/AiHelpTextTests.cs:15-16`
  (`AdrTopicNames`) pins 50 topics. State the count and the rule as the code has them, or
  point at `surl --aihelp` instead of repeating the number.
- `Requirements.md:142` (NFR-007) has a stray ". no `Import`" mid-sentence (full stop
  where a semicolon belongs). Low.
- Update "Last updated" to the edit date.

## Acceptance criteria

- [x] NFR-015 and NFR-016 name no Done task as a thing they wait on, and each status claims
      only tests that exist (class and method found in the source).
- [x] NFR-017 has no "Known gaps" naming BL-2318 and lists `McpLimitRefusalDeadlineTests`.
- [x] FR-035 states a topic count (or none) equal to `AiHelpTextTests.AdrTopicNames`.
- [x] NFR-007 reads as one sentence list with correct punctuation.
- [x] `Last updated` carries the edit date.

## Notes

## Log

- 2026-12-05: Created.
- 2026-12-05: Backlog -> Doing.
- 2026-12-05: Doing -> Done. NFR-015 to NFR-017, FR-035 and NFR-007 re-stated from the code in Requirements.md
