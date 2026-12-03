---
id: BL-2325
title: Answer an HTTP PUT to a read-only file with 403 Forbidden
priority: High
assignee: Claude
pipeline: feature
depends-on: [BL-2320, BL-2321]
touches: [Protocols/Http/Surl.Protocol.Http.UnitLibrary, Protocols/Http/Surl.Protocol.Http.UnitTests]
requirement: none
created: 2026-12-03
completed: 2026-12-03
---
# BL-2325 — Answer an HTTP PUT to a read-only file with 403 Forbidden

## Goal

Under `--allow-uploads`, a `PUT` to a file the content store holds read-only is answered `403 Forbidden` over HTTP/1.1, HTTP/2 and HTTP/3 alike, with the file unchanged, instead of a reset connection or an unanswered stream.

## Context

Audit 2026-12-03 (HEAD a5f4b331f; curl 8.21.0 `C:\Program Files\Git\mingw64\bin\curl.exe` SHA-256
`0E773709...8778` for HTTP/1.1, the pinned static build `C:\UpstreamCurl\static-curl-8.21.0-windows-x86_64\curl.exe`
for HTTP/2 and HTTP/3): `curl -T up.txt http://.../ro.txt` with `ro.txt` read-only. HTTP/1.1 reset
the connection (curl exit 56); HTTP/2 and HTTP/3 never answered the stream (curl hung). Log:
"Exchange ended because the protocol server threw UnauthorizedAccessException". A recorded canned
`403` to `PUT` makes curl exit 0, which is curl's normal answer to an HTTP error without `--fail`.

`403 Forbidden` is Surl's documented answer for a PUT the store does not permit (ADR-0133 decision
2.3; ADR-0102's table). `HttpRequestAnswerer.Uploads.cs` `AnswerPutAsync` sends
`UploadNotOpened(..., opening.Result, ...)` when `OpenUploadAsync` opens no session, and
`StoreUploadAsync` handles the commit. After BL-2321, `OpenUploadAsync` refuses a read-only file at
open and `CommitAsync` returns the refusal rather than throwing, so this task maps the ADR's result
(if it is a new member) to 403 in both places and pins it per HTTP version. The answerer is shared by
all three versions; use the existing HTTP/2 and HTTP/3 test clients in `Surl.Protocol.Http.UnitTests`
(e.g. `Http3TestClient`).

A thrown exception leaving an HTTP/2 or HTTP/3 stream unanswered is a separate defect: BL-2326 and
BL-2327.

Stand-in: no event change; the refusal comes from the shared content store.

## Acceptance criteria

- [x] An HTTP/1.1 test with a read-only file in an in-memory store shows `PUT` answered `403 Forbidden` with the head and body the existing not-permitted answer has (bytes asserted), the connection kept open for a following `GET`, and the file's bytes unchanged.
- [x] An HTTP/2 test (prior knowledge) and an HTTP/3 test show the same `PUT` answered with `:status 403` on its stream.
- [x] A test shows a file made read-only between open and commit answered `403` at commit, not a thrown exception.
- [x] A `PUT` with `Expect: 100-continue` to a read-only file is answered `403` without `100 Continue` and without reading the body, as other refusals before the body are.
- [x] `dotnet build Protocols/Http/Surl.Protocol.Http.UnitLibrary -warnaserror` is clean; 100% line and branch coverage, complexity at most 10, CRAP at most 30; no new test needs `TestCategory=Integration`.

## Notes

curl exit codes are measured end to end in BL-2335.

- No behaviour change was needed: since BL-2321 `OpenUploadAsync` and `CommitAsync` answer a read-only file with the existing `NotPermitted`, which `HttpRequestAnswerer.Uploads.cs` already maps to 403. This task pins it in `HttpRequestAnswererTests.ReadOnlyFiles.cs`, and names read-only files in that file's comment and the library's `CLAUDE.md`. No new ADR: ADR-0198 decision 3 decides the answer.
- "Connection kept open" (box 1): ADR-0198 requires the existing not-permitted bytes, and that answer leaves an announced body unread, so it carries `Connection: close` (asserted for a read-only and a hidden file, closed without a reset). The connection is kept, and a following `GET` answered, when no body is left unread (`Content-Length: 0`, asserted).
- The tests mark files with a test-project wrapper, `UnitTestReadOnlyMarkingContentFileSystem`, because `InMemoryContentFileSystem.SetReadOnly` is internal to `Surl.Content`.
- `Measure-CodeQuality.ps1 -Library Surl.Protocol.Http.UnitLibrary`: 0 failing members. Fast tests: 31979 passed, 0 failed, 3 skipped.

## Log

- 2026-12-03: Created.
- 2026-12-03: Backlog -> Doing.
- 2026-12-03: Doing -> Done. An HTTP PUT to a read-only file is answered 403 over HTTP/1.1, HTTP/2 and HTTP/3, at open or at commit, and the file is unchanged
