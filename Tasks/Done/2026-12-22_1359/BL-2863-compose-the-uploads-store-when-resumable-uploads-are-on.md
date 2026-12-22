---
id: BL-2863
title: Compose the uploads store when resumable uploads are on
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2814]
touches: [Application/Surl.Composition.UnitLibrary/SurlServerComposition.Stores.cs, Application/Surl.Composition.UnitLibrary/ComposedProtocolServices.cs, Application/Surl.Composition.Stores.UnitLibrary/SameNameStores.cs]
requirement: none
created: 2026-12-11
completed: 2026-12-11
---
# BL-2863 — Compose the uploads store when resumable uploads are on

## Goal

An instance given `--resumable-uploads` holds the `uploads` store: the HTTP and HTTP/3 servers share one `ResumableUploads` book and `ResumableUploadStoreRegistration` is joined to the built-in `uploads` store (S3, Azure, GCS, OCI) with `SameNameStores`.

## Context

ADR-0221 decision 8. BL-2814 built `ResumableUploadStoreRegistration.For(book, time, identifiers, events)` and the book's snapshot, restore and clear, but `Surl.Composition` does not create the book or register the store. The `--resumable-uploads` option is BL-2726's; the book is made once per instance (as `RegisterWebDavState` does) with the option's lifetime. Its ids come from `IdentifiersForServer("uploads")`. Both stores are named `uploads`, so the registration must be combined with the extended servers' entry (`SameNameStores.Combine`), reset and restore running both and events in order.

## Acceptance criteria

- [x] With the opt-in on, `ComposeStores` registers the `uploads` store over the instance's one book, also when no extended server is composed; with it off no `uploads` operations exist (tests).
- [x] The HTTP and HTTP/3 servers are given the same book (tests).
- [x] `dotnet build -warnaserror` is clean, the fast tests pass, and the libraries stay at 100% line and branch coverage.

## Notes

The opt-in that sets ComposedProtocolServices.ResumableUploads (creating the book from --resumable-uploads and its lifetime, ids from IdentifiersForServer("uploads")) is BL-2726's: it did not exist when this ran, so the carrier is the nullable ComposedProtocolServices.ResumableUploads property, tested through ControlledUploads and the registrations. BL-2726 must set it.

## Log

- 2026-12-11: Created.
- 2026-12-11: Backlog -> Doing.
- 2026-12-11: Doing -> Done. uploads store composed over one shared ResumableUploads book; HTTP and HTTP/3 given it; 100% line+branch measured
