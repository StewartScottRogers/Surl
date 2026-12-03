---
id: BL-2334
title: Let the control endpoint mark a stored file read-only
priority: Low
assignee: Claude
pipeline: feature
depends-on: [BL-2320, BL-2322, BL-2333]
touches: [Application/Surl.Control.UnitLibrary, Application/Surl.Control.UnitTests, Application/Surl.Composition.UnitLibrary]
requirement: none
created: 2026-12-03
completed: 2026-12-03
---
# BL-2334 — Let the control endpoint mark a stored file read-only

## Goal

The loopback control endpoint accepts the request BL-2320's ADR names to mark a stored file read-only or writable, so a non-.NET test suite can do what BL-2333 gives a .NET one.

## Context

"Configuration as data. One configuration model serves the command line, the `-K` file,
`Surl.Api`, `Surl.Mcp` and the loopback control endpoint" (root `CLAUDE.md`). The control endpoint
lives in `Application/Surl.Control.UnitLibrary` (`ControlEndpoint.cs`, `IControlTarget.cs`, which
already has `DeleteFileAsync` and a seed-file member); the composition's implementation is
`Application/Surl.Composition.UnitLibrary/ComposedControlTarget.cs`, which calls `ComposedStores`
(BL-2333 adds the pass-through there). Add the `IControlTarget` member, the route and its JSON body
as the ADR names them, and the `ComposedControlTarget` one-liner (the third `touches` entry).

Skip this task's code only if BL-2320's ADR decides the control endpoint does not get it; then move
it to `Deferred` with that reason via `/task-run`.

Stand-in: same store and events as BL-2333.

## Acceptance criteria

- [x] `IControlTarget` has the ADR's member; `ControlEndpoint` routes the ADR's request to it, tested in `Surl.Control.UnitTests` with a fake target: success, a missing file and a folder each answered with the ADR's status and JSON error.
- [x] `ComposedControlTarget` implements it through `ComposedStores`, and a composition-level test (existing control target tests) shows a seeded file refused for upload after the request.
- [x] The control endpoint's documentation (the `CLAUDE.md` in `Application/Surl.Control.UnitLibrary` or the doc it points to for routes) lists the request.
- [x] `dotnet build Application/Surl.Control.UnitLibrary -warnaserror` is clean; 100% line and branch coverage, complexity at most 10, CRAP at most 30.

## Notes

## Log

- 2026-12-03: Created.
- 2026-12-03: ADR-0198 (BL-2320) wins where this task differs: the routes are PUT and DELETE /v1/read-only-files/{path}, with no body (decision 6).
- 2026-12-03: Backlog -> Doing. Claimed by a Claude subagent (coordinator session)
- 2026-12-03: Doing -> Done. PUT/DELETE /v1/read-only-files/{path} mark a stored file read-only or writable via IControlTarget.SetFileReadOnlyAsync
