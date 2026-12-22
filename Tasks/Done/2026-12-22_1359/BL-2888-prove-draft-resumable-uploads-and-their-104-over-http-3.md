---
id: BL-2888
title: Prove draft resumable uploads and their 104 over HTTP/3
priority: Normal
assignee: Claude
pipeline: feature
depends-on: []
touches: [Protocols/Http/Surl.Protocol.Http.UnitTests]
requirement: none
created: 2026-12-12
completed: 2026-12-12
---
# BL-2888 — Prove draft resumable uploads and their 104 over HTTP/3

## Goal

Draft resumable uploads, and the 104 that announces them, are proven over HTTP/3 as they are over HTTP/1.1 and HTTP/2.

## Context

BL-2725 (e985461d5) proved creation, offset, resume, completion, cancel and the `104 Upload Resumption Supported` interim response on HTTP/1.1 (`HttpProtocolServer`) and HTTP/2 (`Http2StreamAnswerWriter`). The answerer is shared with HTTP/3, but nothing tests it there, and ADR-0201 decides how HTTP/3 sends an interim response.

## Acceptance criteria

- [x] Tests over HTTP/3 in `Surl.Protocol.Http.UnitTests` prove creation with the `104` ahead of the `201`, a resumed append, completion stored in the content store, and a `409` on a wrong offset.
- [x] Any fault found is fixed, with the coverage of each library changed measured at 100% line and branch.

## Notes

## Log

- 2026-12-12: Created.
- 2026-12-12: Backlog -> Doing.
- 2026-12-12: Doing -> Done. Draft resumable uploads, the 104 before the 201, resumed append, completion and 409 proven over HTTP/3; no fault found
