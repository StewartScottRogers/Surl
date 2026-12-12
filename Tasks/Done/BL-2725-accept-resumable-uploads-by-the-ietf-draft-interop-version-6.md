---
id: BL-2725
title: Accept resumable uploads by the IETF draft, interop version 6
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2724, BL-2816]
touches: [Protocols/Http/Surl.Protocol.Http.UnitLibrary, Protocols/Http/Surl.Protocol.Http.UnitTests]
requirement: none
created: 2026-12-11
completed: 2026-12-12
---
# BL-2725 — Accept resumable uploads by the IETF draft, interop version 6

## Goal

With ADR-0221's opt-in, a request carrying `Upload-Draft-Interop-Version: 6` is a resumable upload by the draft:
- A creation request (`Upload-Complete: ?0`, with or without a body) is answered with the upload's `Location`, plus a `104 Upload Resumption Supported` where the draft sends one.
- `HEAD` gives `Upload-Offset`.
- `PATCH` appends.
- `Upload-Complete: ?1` stores the file.

It never stores a creation `PUT` as an empty file.

## Context

Source: `Z:\repos\Surly\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`, item 13. Today the draft's creation `PUT` is stored as an empty file and answered `201` with no `Location`. ADR-0221 (BL-2723) names the draft revision and the rules. BL-2724 built the shared upload state; reuse it.

Oracle: specification (ADR-0210, ADR-0221): the draft revision ADR-0221 names (`draft-ietf-httpbis-resumable-upload-05`, which is interop version 6), for `Upload-Complete`, `Upload-Offset`, `Upload-Length`, `Upload-Limit` if that revision has it, the `104` interim response, and offset mismatch handling. Test bytes are written from it.

## Acceptance criteria

- [x] First read the full text of draft -05 and settle the points ADR-0221 marks unverified (append success status, `Upload-Complete` in an append response, `Upload-Limit` keys and units, `Location` on a `?0` creation, the `104` wording); amend ADR-0221 where the text differs.
- [x] A creation request with `Upload-Draft-Interop-Version: 6` and `Upload-Complete: ?0` answers with the upload's `Location` and the fields the revision names, and no file is stored yet (tests).
- [x] `HEAD` reports the offset, `PATCH` with `Upload-Offset` appends, a wrong offset is answered as the revision says, and `Upload-Complete: ?1` stores the file (tests).
- [x] A `PUT` without the draft's fields is stored as before (a test).
- [x] The interim `104` is written where the revision requires it, on HTTP/1.1 and HTTP/2 (tests).
- [x] `dotnet build -warnaserror` is clean, the fast tests pass, and the library stays at 100% line and branch coverage.

## Notes

- Draft revision: draft-ietf-httpbis-resumable-upload-05 (interop 6), read 2026-12-12. ADR-0221 Amendment 1 records the settled points (append is 201; Upload-Limit keys; Location on creation; 104 rules).
- Code: HttpRequestAnswerer.DraftResumableUploads.cs; the book gained UnknownLength, ResumableCompletion and the LengthMismatch outcome. Measured Surl.Protocol.Http.UnitLibrary: 100% line, 100% branch, worst CRAP 10, CA1502 clean.
- Not built: optimistic recording of a ?1 creation (a PUT with ?1 is stored as before); a login bound to a PATCH body.

## Log

- 2026-12-11: Created.
- 2026-12-11: ADR-0221 decided: draft -05 is interop 6; depends on BL-2816 for the 104; a creation PUT with Upload-Complete is an upload only with --resumable-uploads (a PUT without it is stored as before); added a criterion to verify the unverified points.
- 2026-12-12: Backlog -> Doing.
- 2026-12-12: Doing -> Done. A client can create (PUT or POST with Upload-Complete: ?0), see the offset (HEAD), resume (PATCH), finish (Upload-Complete: ?1) and cancel (DELETE) an IETF draft -05 resumable upload; the 104 goes ahead of the 201 for interop version 6
