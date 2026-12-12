---
id: BL-2724
title: Accept tus 1.0 resumable uploads: creation, offset HEAD and PATCH
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2723, BL-2813]
touches: [Protocols/Http/Surl.Protocol.Http.UnitLibrary, Protocols/Http/Surl.Protocol.Http.UnitTests]
requirement: none
created: 2026-12-11
completed: 2026-12-11
---
# BL-2724 — Accept tus 1.0 resumable uploads: creation, offset HEAD and PATCH

## Goal

With ADR-0221's opt-in, the HTTP server does the following:
- answers `OPTIONS` with `Tus-Resumable: 1.0.0`, `Tus-Version: 1.0.0` and `Tus-Extension: creation`;
- creates an upload on `POST` with `Upload-Length`, answering `201` with `Location`;
- answers `HEAD` on the upload URL with `Upload-Offset` and `Upload-Length`;
- appends `PATCH` bodies at the offset;
- stores the file in the served folder once the offset reaches the length.

## Context

Source: `Z:\repos\Surly\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`, item 13. ADR-0221 (BL-2723) is the design. The existing upload path (`HttpRequestAnswerer.Uploads.cs`, `HttpUploadStream`) is where a finished file is stored. Uploads in progress are kept where ADR-0221 says, never in the served folder. The opt-in arrives as constructor data; BL-2726 adds the option. ADR-0221 decisions: upload URL `/.surl-uploads/<id>`, destination is the creation path, staging in memory (`ResumableUploads`, 64 uploads, 256 MiB), expiry sliding on `TimeProvider`, limits `413`/`507`, `DELETE` in, `Upload-Expires` sent, `Upload-Metadata` kept; creation-with-upload, defer-length, checksum and concatenation are BL-2815. The `uploads` store is BL-2814.

Oracle: specification (ADR-0210, ADR-0221), tus 1.0.0 (Core Protocol and Creation). Request bytes in tests are written from that document.

## Acceptance criteria

- [x] `OPTIONS` answers with the tus fields when opted in, and as before when not (tests).
- [x] `POST` with `Tus-Resumable: 1.0.0` and `Upload-Length` answers `201` with a `Location`, and `HEAD` there answers `Upload-Offset: 0` (tests).
- [x] `PATCH` with `Content-Type: application/offset+octet-stream` and the right `Upload-Offset` appends and answers `204` with the new offset. A wrong offset is `409`, and a missing `Tus-Resumable` is `412` (tests).
- [x] An append cut short by a `drop;after-received-bytes=<n>;command=PATCH` fault (ADR-0221 decision 9, built by BL-2813; `after-bytes` counts bytes sent and cannot do this) keeps the bytes that arrived, `HEAD` reports them, and a further `PATCH` completes the file (a test).
- [x] The finished file is in the served folder with the bytes sent, and the event stream shows `Created`, each `Appended` and `Completed` as `StoreChangedEvent` changes of store `uploads` (ADR-0221 decision 10) (tests).
- [x] `dotnet build -warnaserror` is clean, the fast tests pass, and the library stays at 100% line and branch coverage.

## Notes

Built in Surl.Protocol.Http.UnitLibrary: ResumableUploads (the book), HttpRequestAnswerer.ResumableUploads.cs, TusUploadMetadata; the opt-in is the `ResumableUploads` init property of HttpProtocolServer and Http3ProtocolServer (BL-2726 sets it). OPTIONS advertises `creation,expiration,termination` as ADR-0221 decision 7 says (all three are built here). Until BL-2725 builds the draft, every upload request without Tus-Resumable is 412. Not done here: a login bound to a PATCH body (digest auth-int) is not judged at completion; the answerer's body-checked path reads such a body first. Measured with Measure-CodeQuality.ps1: Surl.Protocol.Http.UnitLibrary line 100, branch 100, 554 members, 0 failing, worst CRAP 10. Upstream curl was not measured: it has no tus option and the bytes are written from the tus 1.0.0 specification (ADR-0221 Oracle).

## Log

- 2026-12-11: Created.
- 2026-12-11: ADR-0221 decided: depends on BL-2813 for the fault (the recipe's `drop;after-bytes;command=PATCH` is refused today and counts bytes sent); criteria rewritten for the `after-received-bytes` key and the `StoreChangedEvent` names; design decisions added to Context.
- 2026-12-11: Backlog -> Doing.
- 2026-12-11: Doing -> Done. The HTTP server serves tus 1.0 resumable uploads (creation, HEAD offset, PATCH append, DELETE, expiry, events) when given a ResumableUploads book under --allow-uploads; a PATCH cut by drop;after-received-bytes keeps its bytes.
