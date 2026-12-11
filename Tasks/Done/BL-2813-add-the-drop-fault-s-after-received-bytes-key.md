---
id: BL-2813
title: Add the drop fault's after-received-bytes key
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2723]
touches: [Foundation/Surl.Protocol.Abstractions.UnitLibrary/FaultRule.cs, Foundation/Surl.Core.UnitLibrary/FaultPlan.cs, Application/Surl.Cli.UnitLibrary/CommandLineOptions.cs, Application/Surl.Api/SurlFault.cs, Documentation/Planning/Decisions/ADR-0124-surl-is-a-stand-in-for-tests.md]
requirement: none
created: 2026-12-11
completed: 2026-12-11
---
# BL-2813 — Add the drop fault's after-received-bytes key

## Goal

`--fault drop;after-received-bytes=<n>;command=PATCH` cuts a request body after n bytes read, keeps those bytes for a resumable upload, and aborts the connection.

## Context

Source: ADR-0221 (BL-2723), from item 13 of `Z:\repos\Surly\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`. The recipe's `drop;after-bytes=<n>;command=PATCH` is refused today (`after-bytes` counts bytes sent and cannot take `command`). ADR-0221 decision 9 amends ADR-0124 decision 4 with the new key; read both, and the ADR-0188 `close` rules. Tell the Surly book, by a note in this task's Log, that the recipe's spelling changes.

## Acceptance criteria

- [x] `FaultRule.AfterReceivedBytes` and the `--fault` key parse as ADR-0221 decision 9 says, with its refusals (with `after-bytes`, at `stage=accept`, out of range 0 to 2^31-1), also in the `-K` file (tests).
- [x] The HTTP request-body read stops at n, hands the n bytes to the body's consumer, aborts the connection and publishes one `FaultAppliedEvent` (tests; the resumable upload keeping the bytes is BL-2724's test).
- [x] `SurlFault.AfterReceivedBytes` in `Surl.Api` and the `--aihelp` `testing` text name it, and ADR-0124's key table is amended in the same diff.
- [x] `dotnet build -warnaserror` is clean, the fast tests pass, and every touched library stays at 100% line and branch coverage.

## Notes

## Log

- 2026-12-11: Created.
- 2026-12-11: ADR-0221 filed this task.
- 2026-12-11: Backlog -> Doing.
- 2026-12-11: Note for the Surly book: the recipe's spelling `drop;after-bytes=<n>;command=PATCH` is refused; use `drop;after-received-bytes=<n>;command=PATCH` (ADR-0221 decision 9). Built: FaultRule.AfterReceivedBytes, FaultPoint.ReadsRequestBody, the --fault key (also -K), SurlFault.AfterReceivedBytes, the HTTP body cut (ReceivedBytesCutBody), --aihelp testing text, ADR-0124 table. Coverage measured 100% line and branch, 0 failing members, for Protocol.Abstractions, Core, HttpMessage, Protocol.Http, Cli, Composition, Mcp.UnitLibrary, Api and Cli.Help.
- 2026-12-11: Doing -> Done. drop;after-received-bytes=<n> cuts an HTTP request body after n bytes, hands them to the consumer, aborts the connection and publishes one FaultAppliedEvent; --fault, -K, SurlFault, aihelp and ADR-0124 carry it
