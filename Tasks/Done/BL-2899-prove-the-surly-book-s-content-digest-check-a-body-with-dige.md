---
id: BL-2899
title: Prove the Surly book's content-digest-check-a-body-with-digest-fields-in-csharp exchange through Surl.Api with no HttpListener
priority: Normal
assignee: Claude
pipeline: direct
depends-on: []
touches: [Application/Surl.Api.UnitTests/SurlyRecipeContentDigestTests.cs]
requirement: none
created: 2026-12-12
completed: 2026-12-12
---
# BL-2899 — Prove the Surly book's content-digest-check-a-body-with-digest-fields-in-csharp exchange through Surl.Api with no HttpListener

## Goal

A Surl.Api test serves a file with `Content-Digest` and `Repr-Digest` fields chosen per path, one right and one wrong on purpose, so the Surly recipe can drop its own `HttpListener`.

## Context

Source: `Z:\repos\Surly\Documentation\Bug-Reports\2026-12-11T1520-Surl-bug-report.md`, row 3 (an addition to row 3 of `Completed/2026-12-10T2320-Surl-bug-report.md`, filed on Surl v0.1.18). The waiting recipe is `Z:\repos\Surly\Book\parts\04-advanced\chapters\10-checking-what-a-download-delivered\recipes\content-digest-check-a-body-with-digest-fields-in-csharp` (read `program.cs` and `recipe.adoc`; read only, never edit or commit in the Surly repository). Per-path response fields were built after v0.1.18: ADR from BL-2616, the server side (BL-2617), `--add-header` (BL-2618), the `SurlServerOptions` member (BL-2619), prose (BL-2620) and the curl pin (BL-2621). Digest values come from RFC 9530 (`sha-256` of the served bytes, as a Structured Field byte sequence), computed by the test, never from the Curl port.

## Acceptance criteria

- [x] `Application/Surl.Api.UnitTests/SurlyRecipeContentDigestTests.cs` starts a server through `Surl.Api` on port 0 with only `SurlServerOptions`, serves a file the test seeds, adds a correct `Content-Digest` and `Repr-Digest` on one path and a wrong one on another, and asserts both answers' fields and bodies as the recipe reads them.
- [x] The test checks the correct digest against the body itself (RFC 9530 section 2 and 3) and shows the wrong one does not match.
- [x] If the recipe also needs a digest surl computes itself rather than one the test supplies, that is filed as its own task and named in Notes; no criterion here is weakened to fit.
- [x] `dotnet build -warnaserror` is clean and the fast tests pass.

## Notes

Test: `StartAsync_DigestFieldsChosenPerPath_ServeOneRightAndOneWrongForTheSameBody`, a partial of `SurlServerTests` in `SurlyRecipeContentDigestTests.cs` (the folder's partial-class pattern). Recipe writer uses: `var o = new SurlServerOptions { ListenUrls = { "http://127.0.0.1:0" } }; o.Files["report.json"] = bytes; o.Files["report-changed.json"] = bytes; o.ResponseHeaders.Add($"/report.json=Content-Digest: sha-256=:{b64}:"); o.ResponseHeaders.Add($"/report.json=Repr-Digest: sha-256=:{b64}:");` and the same two items with a wrong digest on `/report-changed.json` (md5, sha-512 and garbled values are just other item values). The recipe only needs digests the test supplies (its report is fixed), so no surl-computed digest task was filed. The POST half of the recipe (digests the API receives) is the Curl port client, not Surl.

## Log

- 2026-12-12: Created.
- 2026-12-12: Backlog -> Doing.
- 2026-12-12: Doing -> Done. Surl.Api test serves one file with right and wrong Content-Digest/Repr-Digest per path through SurlServerOptions.ResponseHeaders, no HttpListener
