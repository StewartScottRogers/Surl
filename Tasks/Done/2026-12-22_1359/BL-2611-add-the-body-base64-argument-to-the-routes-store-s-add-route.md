---
id: BL-2611
title: Add the body_base64 argument to the routes store's add_route
priority: High
assignee: Claude
pipeline: feature
depends-on: [BL-2610]
touches: [Application/Surl.Composition.Stores.UnitLibrary/ScriptedResponseStoreRegistration.cs, Application/Surl.Composition.Stores.UnitTests/ScriptedResponseStoreOperationsTests.cs]
requirement: none
created: 2026-12-11
completed: 2026-12-11
---
# BL-2611 — Add the body_base64 argument to the routes store's add_route

## Goal

Every host can script a byte-exact body: `--seed routes:add_route;method=POST;path=/x;body_base64=<base64>`, `RunStoreOperationAsync`, the control endpoint and `run_store_operation` all accept it.

## Context

Source: `Z:\repos\Surly\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`, item 2 (the Connect RPC recipe and its agent twin). BL-2609 decides the argument and BL-2610 gives `ScriptedHttpResponses` a byte body.

`ScriptedResponseStoreRegistration.Operations` describes `add_route`'s arguments as data. Add `body_base64` there as a `StoreArgumentType.Text` argument holding base64 (ADR-0201 amendment 2026-12-11: `Bytes` would mean base64 over JSON and UTF-8 in a `--seed` item), which the store decodes. Because the description is data, every host gets it with no host code. Being Text, it needs no change to the generic seed path; the store decodes it.

Oracle: upstream curl, measured in BL-2615. This task only exposes the argument.

## Acceptance criteria

- [x] `add_route` describes `body_base64` (Text, optional, base64), and `list_store_operations` lists it (a test).
- [x] A test in `ScriptedResponseStoreOperationsTests.cs` seeds a route with `body_base64` and finds those bytes answered.
- [x] `body` and `body_base64` given together, and base64 that does not decode, are each the store's refusal with a text naming the argument, never its value.
- [x] With `body_base64` and no `content_type` the route answers `application/octet-stream`; a given `content_type` is kept; the 1 MiB limit is on the decoded bytes (tests).
- [x] A `--seed routes:add_route;...;body_base64=AAEC/w==` item seeds the bytes 00 01 02 FF (a test through the seed path).
- [x] `dotnet build -warnaserror` is clean, the fast tests pass, and the library stays at 100% line and branch coverage.

## Notes

## Log

- 2026-12-11: Created.
- 2026-12-11: BL-2609 decided `body_base64` is Text (not Bytes) and defaults to `application/octet-stream`; criteria adjusted. A `--seed` item is 4096 characters, so a seeded body is about 3 KiB; larger bodies go through run_store_operation or the control endpoint.
- 2026-12-11: Backlog -> Doing.
- 2026-12-11: Doing -> Done. body_base64 added to add_route; coverage 100%, fast tests green
