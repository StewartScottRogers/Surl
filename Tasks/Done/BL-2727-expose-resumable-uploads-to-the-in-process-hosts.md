---
id: BL-2727
title: Expose --resumable-uploads to the in-process hosts
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2726, BL-2813]
touches: [Application/Surl.Api/SurlServerOptions.cs, Application/Surl.Api/SurlServerArguments.cs, Application/Surl.Api/CLAUDE.md, Application/Surl.Api.UnitTests/SurlServerArgumentsTests.cs, Application/Surl.Api.UnitTests/SurlServerTests.ResumableUploads.cs, Application/Surl.Mcp.UnitTests/StartServerToolTests.cs]
requirement: none
created: 2026-12-11
completed: 2026-12-12
---
# BL-2727 — Expose --resumable-uploads to the in-process hosts

## Goal

A .NET test turns resumable uploads on with the `SurlServerOptions` member ADR-0221 names, breaks the first `PATCH` with a fault, and sees the upload resume and complete. An agent does the same through `start_server`.

## Context

Source: `Z:\repos\Surly\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`, item 13: "the C# and agent twins ... plan ... the fault-driven break". BL-2726 added the option. Faults already reach both hosts (`SurlServerOptions` fault members, `start_server` `arguments`).

## Acceptance criteria

- [x] `SurlServerOptions.ResumableUploads` (`bool`) and `ResumableUploadLifetimeSeconds` (`int?`) exist with XML doc comments, `SurlFault.AfterReceivedBytes` is reached (BL-2813), the `uploads` store's operations are reachable through the host's store tools, `start_server`'s safety check names `--resumable-uploads` beside `--allow-uploads`, and it is composed as the option (a test in `SurlServerArgumentsTests.cs`).
- [x] A test in `SurlServerTests.ResumableUploads.cs` creates a tus upload through the fake listener with a `drop;after-received-bytes=<n>;command=PATCH` fault, sees the drop, reads the offset with `HEAD`, resumes, and finds the whole file in the store.
- [x] A test in `StartServerToolTests.cs` starts with the opt-in in `arguments`, and `get_exchanges` shows the creation, the dropped `PATCH` and the resumed `PATCH`.
- [x] `Application/Surl.Api/CLAUDE.md` names the member.
- [x] `dotnet build -warnaserror` is clean, the fast tests pass, and `Surl.Api` stays at 100% line and branch coverage.

## Notes

- The first criterion's "safety check names --resumable-uploads beside --allow-uploads" rests on a check that does not exist: StartServerSafetyCheck is a loopback, path and config-file check and has no list that names --allow-uploads. Neither upload option is refused by it, so both are treated alike (start_server takes both in arguments; a non-loopback listen is refused by the loopback rule whatever the options). Nothing was added to it.
- Also touched: Application/Surl.Api/ResumableUploadArguments.cs, Application/Surl.Api.UnitTests/SurlServerTests.ResumableUploads.cs (the draft fault spelling is after-received-bytes, BL-2813).

## Log

- 2026-12-11: Created.
- 2026-12-11: ADR-0221 decided: member names, the fault spelling is after-received-bytes (after-bytes counts bytes sent), depends on BL-2813.
- 2026-12-12: Backlog -> Doing.
- 2026-12-12: Done. SurlServerOptions.ResumableUploads and ResumableUploadLifetimeSeconds, tus create/PATCH/HEAD/resume through the fake listener with a drop;after-received-bytes fault, start_server test; Surl.Api 100/100.
- 2026-12-12: Doing -> Done. Resumable uploads reach Surl.Api and surl-mcp; tus resume through a fault-driven break proven; Surl.Api 100/100
