---
id: BL-2786
title: Register the webdav store with its operations, reset, snapshot and event subscription (ADR-0213)
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2659, BL-2660]
touches: [Application/Surl.Composition.Stores.UnitLibrary/WebDavStoreRegistration.cs, Application/Surl.Composition.Stores.UnitTests/WebDavStoreRegistrationTests.cs, Protocols/Http/Surl.WebDav.UnitLibrary, Protocols/Http/Surl.WebDav.UnitTests]
requirement: none
created: 2026-12-11
completed:
---
# BL-2786 — Register the webdav store with its operations, reset, snapshot and event subscription (ADR-0213)

## Goal

The webdav store of ADR-0213 decision 6 is registered when --webdav is given: it holds WebDavState's dead properties and locks, resets, snapshots and restores them, follows other protocols' deletes and renames, and serves its five operations to every host.

## Context

Source: Z:\repos\Surly\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md, item 25. ADR-0213 (BL-2650) decisions 6 and 7. BL-2659 and BL-2660 keep dead properties and locks in WebDavState inside Surl.WebDav; this task wraps that state as an ISurlStore keyed by the StoreName webdav (ADR-0200, as the other *StoreRegistration classes do), and is the one place the registration is made. Oracle: specification (ADR-0210); no upstream curl part.

## Acceptance criteria

- [ ] WebDavStoreRegistration registers the store only when --webdav is given (a test with and without), in the dependency order ADR-0200 gives (after content).
- [ ] Reset empties properties and locks; a snapshot holds both with locks' absolute expiry, and a restore returns them and drops a lock already expired on the injected clock (tests).
- [ ] The operations set_property, list_properties, list_locks, elease_lock and clear are described as data and run through RunStoreOperationAsync; --seed webdav:set_property;... seeds a property (tests).
- [ ] A content Deleted or Renamed event from another protocol drops or moves the path's properties and drops its locks, idempotently with WebDAV's own update (a test).
- [ ] Each change publishes a StoreChangedEvent of store webdav with no token and no property value in it (a test).
- [ ] dotnet build -warnaserror is clean, the fast tests pass, and the library stays at 100% line and branch coverage.

## Notes

## Log

- 2026-12-11: Created.
- 2026-12-11: Backlog -> Doing.
