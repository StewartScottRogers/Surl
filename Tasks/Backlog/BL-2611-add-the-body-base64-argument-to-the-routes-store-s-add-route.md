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
completed:
---
# BL-2611 — Add the body_base64 argument to the routes store's add_route

## Goal

Every host can script a byte-exact body: `--seed routes:add_route;method=POST;path=/x;body_base64=<base64>`, `RunStoreOperationAsync`, the control endpoint and `run_store_operation` all accept it.

## Context

Source: `Z:\repos\Surly\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`, item 2 (the Connect RPC recipe and its agent twin). BL-2609 decides the argument and BL-2610 gives `ScriptedHttpResponses` a byte body.

`ScriptedResponseStoreRegistration.Operations` describes `add_route`'s arguments as data. Add `body_base64` there as a `StoreArgumentType.Bytes` argument. Because the description is data, every host gets it with no host code. Check how a `--seed` item's text value reaches a `Bytes` argument at start. The amendment says it is base64; if the generic seed path does not decode it yet, that decoding belongs to this task.

Oracle: upstream curl, measured in BL-2615. This task only exposes the argument.

## Acceptance criteria

- [ ] `add_route` describes `body_base64` (Bytes, optional), and `list_store_operations` lists it (a test).
- [ ] A test in `ScriptedResponseStoreOperationsTests.cs` seeds a route with `body_base64` and finds those bytes answered.
- [ ] `body` and `body_base64` given together, and base64 that does not decode, are each the store's refusal with a text naming the argument, never its value.
- [ ] A `--seed routes:add_route;...;body_base64=AAEC/w==` item seeds the bytes 00 01 02 FF (a test through the seed path).
- [ ] `dotnet build -warnaserror` is clean, the fast tests pass, and the library stays at 100% line and branch coverage.

## Notes

## Log

- 2026-12-11: Created.
