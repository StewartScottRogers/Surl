---
id: BL-2857
title: Share one WebDavState per instance between PROPFIND and the HTTP servers' PUT guard
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2786, BL-2855]
touches: [Application/Surl.Composition.UnitLibrary/WebDavComposition.cs, Application/Surl.Composition.UnitLibrary/SurlServerComposition.Serving.cs, Application/Surl.Composition.UnitLibrary/SurlServerComposition.UnderTheLock.cs, Application/Surl.Composition.UnitLibrary/ComposedProtocolServices.cs, Application/Surl.Composition.UnitTests/WebDavCompositionTests.cs, Application/Surl.Composition.UnitTests/SurlServerCompositionTests.WebDav.cs]
requirement: none
created: 2026-12-11
completed: 2026-12-12
---
# BL-2857 — Share one WebDavState per instance between PROPFIND and the HTTP servers' PUT guard

## Goal

With `--webdav`, each Surl instance has exactly one `WebDavState`: the one the `webdav` store holds. `Surl.Composition` gives that same object to the `PropfindAnswerer` and to the HTTP/1.x, HTTP/2 and HTTP/3 servers. A lock or dead property made through one is then seen by all, and a store reset or restore reaches every one of them.

## Context

- Today `WebDavComposition.Compose` (`Application/Surl.Composition.UnitLibrary/WebDavComposition.cs`) builds `new PropfindAnswerer(contentStore)` with no state. `SurlServerComposition.UnderTheLock.cs` stores it as `ComposedProtocolServices.WebDav`, and `SurlServerComposition.Serving.cs` passes it to `HttpProtocolServer.WebDav` and `Http3ProtocolServer.WebDav`. No `WebDavState` exists outside tests, so `PROPFIND` lists no `lockdiscovery` and no dead property.
- BL-2786 (Backlog) registers the `webdav` store in `Surl.Composition.Stores` (`WebDavStoreRegistration.cs`). It wraps `WebDavState` as an `ISurlStore` for reset, snapshot, seeding and the cross-protocol delete and rename events. BL-2855 (Backlog) adds `WebDavState? WebDavState { get; init; }` to `HttpProtocolServer` and `Http3ProtocolServer`. This task connects the two. It must not create a second `WebDavState`: take the instance from the registered store, through `ComposedStores`, in whatever way BL-2786 exposes it.
- The state is built with the composition's `TimeProvider` and the identifier random that `--random-seed` seeds, so lock tokens repeat run to run (ADR-0213 decision 7; `ComposedServing`'s `SeededIdentifierRandom`).
- Stand-in: this task is what makes locks and dead properties observable and controllable from a test. Store changes reach the event stream through BL-2786's `StoreChangedEvent`s. Reset and snapshot act on the object the servers use. No new fault.
- Out of scope: handing `LOCK`, `UNLOCK` and `PROPPATCH` to the dispatch (BL-2858), and `COPY` and `MOVE` (BL-2859).

## Acceptance criteria

- [x] `WebDavCompositionTests`: with `--webdav`, the `PropfindAnswerer`, the HTTP server and the HTTP/3 server all hold the same `WebDavState` object, and it is the `webdav` store's. Without `--webdav`, none of them holds one.
- [x] `SurlServerCompositionTests.WebDav.cs`: a composed instance with `--webdav --allow-uploads` and a login works end to end. With a lock granted through the store's state, a `PUT` over HTTP/1.1 is `423`, and `PROPFIND` `Depth: 0` lists the lock in `lockdiscovery`. After the store is reset, the same `PUT` succeeds.
- [x] Two instances composed side by side have separate states: a lock in one does not block the other (a test).
- [x] With `--random-seed`, two composed instances give the same first lock token (a test).
- [x] `dotnet build Application/Surl.Composition.UnitTests -warnaserror` is clean, the fast tests pass, and `Surl.Composition.UnitLibrary` stays at 100% line and branch coverage.

## Notes

The state is made by WebDavComposition.ComposeState before ComposedProtocolServices (the answerer needs it), set as ComposedProtocolServices.WebDavState, and RegisterWebDavState registers that same object as the webdav store's. Tests: WebDavSharedStateCompositionTests, SurlServerCompositionTests.WebDavLocks.cs (LOCK over one listener, PUT 423 over another, token 204, reset frees, OPTIONS DAV: 1, 2, PROPFIND lockdiscovery, two instances separate, seeded tokens equal). Coverage Surl.Composition.UnitLibrary 100/100. Reset/snapshot already act on this object through BL-2786's webdav store; no further store needed.

## Log

- 2026-12-11: Created.
- 2026-12-12: Backlog -> Doing.
- 2026-12-12: Doing -> Done. One WebDavState per instance shared by PROPFIND, HTTP/1.x/2/3 PUT guard and the webdav store
