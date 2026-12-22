---
id: BL-2723
title: Decide how the HTTP server accepts resumable uploads
priority: Normal
assignee: Claude
pipeline: docs
depends-on: [BL-2622]
touches: [Documentation/Planning/Decisions/ADR-0221-the-http-server-accepts-resumable-uploads.md, Documentation/Planning/Decisions/README.md, Documentation/Product/Requirements.md]
requirement: none
created: 2026-12-11
completed: 2026-12-11
---
# BL-2723 — Decide how the HTTP server accepts resumable uploads

## Goal

ADR-0221 decides how the HTTP server accepts resumable uploads by two protocols:
- tus 1.0 (Core Protocol and the Creation extension);
- the IETF draft `draft-ietf-httpbis-resumable-upload` at interop version 6.

The server answers `HEAD` with `Upload-Offset`, appends `PATCH` bodies at the offset (`409` on a mismatch), and stores the file only once the upload is complete.

## Context

Source: `Z:\repos\Surly\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`, item 13. Waiting on it: `resumable-upload-resume-a-broken-upload` and its C# and agent twins. The twins plan to break the first append with `--fault drop;after-bytes=<n>;command=PATCH` and watch the client resume.

The repro on v0.1.18 behaves like this:
- With `--allow-uploads`, `OPTIONS` is `405`.
- The draft's creation `PUT` (`Upload-Complete: ?0`, `Upload-Length: 110`, no body) is stored as an empty file and answered `201` with no `Location`.

The report asks for this under `--allow-uploads`. But a `PUT` stored as a file is today's behaviour, and configuration as data says defaults keep today's behaviour. So the ADR decides between two options, with the reason:
- a separate opt-in (planning name `--resumable-uploads`);
- reading the draft's fields as the switch, so a plain `PUT` is unchanged.

Oracle: specification (ADR-0210):
- tus 1.0.0 (tus.io/protocols/resumable-upload: `Tus-Resumable`, `Tus-Version`, `Tus-Extension`, `Upload-Offset`, `Upload-Length`, `POST` creation with `Location`, `HEAD`, `PATCH` with `application/offset+octet-stream`, `409`, `412`);
- the draft revision whose `Upload-Draft-Interop-Version` is 6, which the ADR names by its revision number and URL.

Pinned upstream curl 8.21.0's `--help all` (reference build in `UpstreamCurlBuilds.json`, SHA-256 0E773709...8778, read 2026-12-11) has no `--resumable-upload`. It can still send each request by hand (`-X`, `-H`, `--data-binary`), and BL-2729 pins that.

## Acceptance criteria

- [x] `ADR-0221-the-http-server-accepts-resumable-uploads.md` is "Decided by Claude under Stewart's delegation", listed in the README, and decides:
  - the opt-in;
  - where incomplete uploads live (memory or a staging folder, never the served folder);
  - the upload URL form;
  - the size limits (ADR-0006);
  - what `OPTIONS` answers with and without the opt-in;
  - the draft revision.
- [x] The ADR decides the `PATCH` rules for both protocols: offset mismatch `409`, missing `Tus-Resumable` `412`, completion by length or `Upload-Complete: ?1`, and `DELETE` (tus termination) in or out.
- [x] Stand-in: what the file store and the event stream show (each append, each completion), that an incomplete upload is visible to a test and cleared on reset, and that `drop;after-bytes;command=PATCH` faults apply.
- [x] The ADR names the `SurlServerOptions` member, `start_server`'s reach and the `http` `--aihelp` topic. `Documentation/Product/Requirements.md` gains the row.

## Notes

Decision: ADR-0221. Spec texts read 2026-12-11 (tus 1.0.0; draft -05 = interop 6) by summarizing fetch; four draft points unverified for BL-2725. The recipe's drop;after-bytes;command=PATCH is refused today; new key after-received-bytes (BL-2813). Filed BL-2813 to BL-2816; adjusted BL-2724 to BL-2729.

## Log

- 2026-12-11: Created.
- 2026-12-11: Backlog -> Doing.
- 2026-12-11: Doing -> Done. ADR-0221 decides resumable uploads: separate --resumable-uploads opt-in, in-memory staging, tus and draft-05 rules, uploads store, after-received-bytes fault; BL-2813 to BL-2816 filed
