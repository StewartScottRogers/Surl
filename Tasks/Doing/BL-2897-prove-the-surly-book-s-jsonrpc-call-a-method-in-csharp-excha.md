---
id: BL-2897
title: Prove the Surly book's jsonrpc-call-a-method-in-csharp exchange through Surl.Api with no HttpListener
priority: Normal
assignee: Claude
pipeline: direct
depends-on: []
touches: [Application/Surl.Api.UnitTests/SurlyRecipeJsonRpcCallTests.cs]
requirement: none
created: 2026-12-12
completed:
---
# BL-2897 — Prove the Surly book's jsonrpc-call-a-method-in-csharp exchange through Surl.Api with no HttpListener

## Goal

A Surl.Api test starts a server whose only setup is `SurlServerOptions`, POSTs the JSON-RPC call the Surly recipe makes, and gets the body the test chose, so the recipe can drop its own `HttpListener`.

## Context

Source: `Z:\repos\Surly\Documentation\Bug-Reports\2026-12-11T1520-Surl-bug-report.md`, row 2 (an addition to row 2 of `Completed/2026-12-10T2320-Surl-bug-report.md`, filed on Surl v0.1.18). The waiting recipe is `Z:\repos\Surly\Book\parts\04-advanced\chapters\03-protocols-for-programs\recipes\jsonrpc-call-a-method-in-csharp` (read `program.cs` and `recipe.adoc` for the request it sends and the answer it expects; read only, never edit or commit in the Surly repository). Row 2 itself was built after v0.1.18: scripted routes answering exact bodies (BL-2609, BL-2610, BL-2611, ADR-0201 amendment), `SurlServerOptions.Seeds` (BL-2612) and the POST example (BL-2614), all on `master`. This task proves the recipe's exchange works as built, or finds what is still missing. Expected bytes come from JSON-RPC 2.0 and from what the test seeds, never from the Curl port.

## Acceptance criteria

- [ ] `Application/Surl.Api.UnitTests/SurlyRecipeJsonRpcCallTests.cs` starts a server through `Surl.Api` on port 0 with only `SurlServerOptions` (no `HttpListener`, no command-line text), sends the recipe's POST with `HttpClient`, and asserts the status, `Content-Type` and the exact body it seeded.
- [ ] The test reads the exchange back from the instance's recorded exchanges or event stream, showing the request body the recipe sent.
- [ ] Anything the recipe needs that `SurlServerOptions` cannot express is filed as its own task and named in Notes; no criterion here is weakened to fit.
- [ ] `dotnet build -warnaserror` is clean and the fast tests pass.

## Notes

## Log

- 2026-12-12: Created.
- 2026-12-12: Backlog -> Doing.
