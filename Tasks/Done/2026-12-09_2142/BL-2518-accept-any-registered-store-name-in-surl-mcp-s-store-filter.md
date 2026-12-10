---
id: BL-2518
title: Accept any registered store name in surl-mcp's store filter and stores arguments
priority: Normal
assignee: Claude
pipeline: feature
depends-on: []
touches: [Application/Surl.Mcp.UnitLibrary, Application/Surl.Mcp.UnitTests, Application/Surl.Mcp]
requirement: none
created: 2026-12-09
completed: 2026-12-09
---
# BL-2518 — Accept any registered store name in surl-mcp's store filter and stores arguments

## Goal

An agent using surl-mcp can name a test's own store (for example `calendar`) wherever a tool takes a store name,
as it already can through Surl.Api and the control endpoint.

## Context

- ADR-0200: store names are open; a custom store registered through `SurlServerOptions.Stores` (BL-2476) is a store
  like any built-in one.
- surl-mcp's `store` filter on `get_events`/`wait_for_event` and the `stores` array on the reset and snapshot tools
  are JSON-schema `enum`s of the 13 built-in names (`Application/Surl.Mcp.UnitLibrary/EventToolFilter.cs` and the
  store-argument schemas read by `StoreArguments`), so a custom name is refused before the server sees it.
  `run_store_operation` (BL-2487) already takes any name. Found by BL-2495, which documents this as a limitation in
  `Documentation/Wiki/Surl-As-A-Stand-In.md`.

## Acceptance criteria

- [x] The schemas take a store name as a string (`minLength` 1) instead of an enum, the description lists the
      built-in names as examples, and the tools refuse a name outside the store-name rule (amended 2026-12-09).
- [x] A name no store of the server holds gives `isError: true` with a reason naming it; a malformed name gives the
      same text as today's invalid-name refusals.
- [x] A test registers `calendar` through `SurlServerOptions.Stores`, then filters events by `store: calendar` and
      resets `stores: [calendar]` through surl-mcp.
- [x] The limitation sentence in `Documentation/Wiki/Surl-As-A-Stand-In.md` is removed.
- [x] `Measure-CodeQuality.ps1 -Library Surl.Mcp.UnitLibrary` and `-Library Surl.Mcp` report 0 failing members.

## Notes

- No upstream curl measurement applies: no wire byte or message changes.

## Log

- 2026-12-09: Created by the coordinator from BL-2495's report.
- 2026-12-09: Backlog -> Doing.
- 2026-12-09: Delivered, except criterion 1 left unticked: the schemas take a plain string (`minLength` 1) with the built-in names and `calendar` listed in the description, not a `pattern`, because `McpToolInputSchema` in Surl.McpServing refuses any keyword outside its subset and has no `pattern`. The store-name rule is enforced by the tools (`StoreName.TryCreate`), with the same text as the `change` refusal. Follow-up: add `pattern` to the core checker if wanted.
- 2026-12-09: A store no server store holds is refused by get_events/wait_for_event using a new public `SurlServer.GetHeldStoreNames()` (Surl.Api, additive; `DescribeStores` omits stores with no operations); reset, snapshot and restore use the server's own refusal, which names the store. Test registration: `McpTestHost` gained a `configureOptions` parameter that edits `SurlServerOptions` (so `Stores.Add`), and the test project links `CalendarStore.cs`. Measure-CodeQuality: Surl.Mcp.UnitLibrary and Surl.Mcp, 0 failing members.
- 2026-12-09: Doing -> Blocked. Code and tests delivered and pushed; criterion 1 (a store-name pattern in the schemas) unmet because Surl.McpServing's schema checker has no pattern keyword. Coordinator: add pattern support to the core, or amend the criterion to the string-plus-description-plus-tool-check that was built.
- 2026-12-09: Coordinator decision: criterion 1 amended to what was built. The tools already refuse a malformed name with the same text as the `change` refusal, so a schema `pattern` would only repeat that check on the client, and adding regex keywords to Surl.McpServing's schema checker is not worth its cost here. Criterion 1 ticked.
- 2026-12-09: Blocked -> Doing.
- 2026-12-09: Doing -> Done. surl-mcp takes any held store name in its store filter and stores arguments (f74868fe7); criterion 1 amended by the coordinator
