---
id: BL-2827
title: Take the interim argument of the routes store's add_route operation
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2826]
touches: [Application/Surl.Composition.Stores.UnitLibrary/ScriptedResponseStoreRegistration.cs, Application/Surl.Composition.Stores.UnitTests/ScriptedResponseStoreOperationsTests.cs]
requirement: none
created: 2026-12-11
completed: 2026-12-12
---
# BL-2827 — Take the interim argument of the routes store's add_route operation

## Goal

Every host can give a scripted route interim (1xx) responses through `add_route`. That means `surl --seed routes:add_route;...`, `Surl.Api`'s `RunStoreOperationAsync`, the control endpoint and `surl-mcp`'s `run_store_operation`, so a test makes `surl` send, for example, a `103` and a `104` before a route's answer.

## Context

BL-2825's amendment to `Documentation/Planning/Decisions/ADR-0201-a-test-scripts-http-answers-through-the-routes-store.md` names the argument (for example `interim`) and fixes its grammar, its `StoreArgumentType` and its refusals. Take them from there. BL-2826 made `ScriptedHttpResponses` hold and answer them.

`Application/Surl.Composition.Stores.UnitLibrary/ScriptedResponseStoreRegistration.cs` describes `add_route` as data in `Operations`. The argument list there is where the new optional `StoreArgument` goes, after `keep_on_reset`, with a one-sentence description. `AddRouteOrRefuseAsync` passes it to `ScriptedHttpResponses`. A refusal is the store's own refusal, as for `body_base64` (ADR-0201 amendment BL-2609, point 2). If the amendment says `list_routes` or the `StoreChangedEvent` shows the interim responses, `WriteRoutes` and the published change carry them.

The hosts need no code: they reach `add_route` through the generic store operations (ADR-0200). The argument shows up in `list_store_operations` and `DescribeStores` because it is data. `--aihelp` prose is BL-2828.

Stand-in: seed, reset, snapshot and restore are the `routes` store's (ADR-0201 decision 7). This argument adds no event kind.

## Acceptance criteria

- [x] `ScriptedResponseStoreOperationsTests` adds a route with the new argument through the operation and shows the route answering with the interim responses, in order (through `ScriptedHttpResponses`, no network).
- [x] The same test class shows a `--seed`-style text value (percent-encoded as ADR-0201's BL-2609 amendment says) and a JSON value giving the same route.
- [x] Each refusal the amendment names is the store's refusal, naming the argument and never echoing a field value (tests).
- [x] An `add_route` without the argument behaves byte for byte as before (the existing tests pass unchanged).
- [x] `dotnet build -warnaserror` is clean, the fast tests pass, and `Surl.Composition.Stores.UnitLibrary` stays at 100% line and branch coverage.

## Notes

## Log

- 2026-12-11: Created.
- 2026-12-12: BL-2825's ADR-0201 amendment fixes the design: argument `interim` (Text; status line then Name: value lines, blank line between responses; 100-199 except 101; at most 8 responses, 16 fields, 8192 characters; connection and framing fields refused; none to HTTP/1.0). Read it before starting.
- 2026-12-12: Backlog -> Doing.
- 2026-12-12: Done in the worktree: argument `interim` (`ScriptedInterimResponseText` reads and writes the grammar; `list_routes` shows it; `ScriptedHttpResponses.AddBytesBody` gained the same `interim` overload so `body_base64` routes carry it). Stores library 100% line, 100% branch (measured). Also a Surl.Api `--seed` test with the answer's 103 and 104 heads.
- 2026-12-12: Doing -> Done. interim argument of add_route built; Stores library 100/100 measured
