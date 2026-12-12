---
id: BL-2814
title: Add the uploads store and its resumable upload book
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2724]
touches: [Application/Surl.Composition.Stores.UnitLibrary/ResumableUploadStoreRegistration.cs, Application/Surl.Composition.Stores.UnitTests/ResumableUploadStoreRegistrationTests.cs, Protocols/Http/Surl.Protocol.Http.UnitLibrary/ResumableUploads.cs, Protocols/Http/Surl.Protocol.Http.UnitLibrary/ResumableUploadState.cs, Protocols/Http/Surl.Protocol.Http.UnitLibrary/ResumableUploadSnapshot.cs, Protocols/Http/Surl.Protocol.Http.UnitTests/ResumableUploadsBookTests.cs, Application/Surl.Composition.Stores.UnitLibrary/CLAUDE.md]
requirement: none
created: 2026-12-11
completed: 2026-12-11
---
# BL-2814 — Add the uploads store and its resumable upload book

## Goal

The `uploads` store exists: `seed_upload`, `list_uploads`, `read_upload`, `cancel_upload`, `expire_uploads` and `clear` work, reset empties the book, and snapshot and restore keep every upload.

## Context

Source: ADR-0221 (BL-2723), from item 13 of `Z:\repos\Surly\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`. ADR-0221 decision 8 (operations) and decision 10 (`StoreChangedEvent` change names). Model: ADR-0220's `sse` store and its registration, and ADR-0200. The book itself (`ResumableUploads`) is BL-2724's; this task registers it as a store.

## Acceptance criteria

- [x] `ResumableUploadStoreRegistration` registers `uploads` with the six operations and their refusals (tests). Composing it only when the opt-in is on is BL-2863.
- [x] Reset empties, snapshot and restore keep staged bytes, protocol, metadata and expiry instant, and each publishes its `StoreChangedEvent` (tests).
- [x] `dotnet build -warnaserror` is clean, the fast tests pass, and the libraries stay at 100% line and branch coverage.

## Notes

The book had no protocol, staged-byte read, snapshot, restore or clear, so BL-2814 added them to `ResumableUploads` (additive: `ResumableUploadState.Protocol` defaults to `tus`) and widened its touches. `seed_upload` needs `length` (the book cannot hold an upload with none). Wiring the store into `Surl.Composition`'s `ComposeStores` is filed as a follow-up.

## Log

- 2026-12-11: Created.
- 2026-12-11: ADR-0221 filed this task.
- 2026-12-11: Backlog -> Doing.
- 2026-12-11: Doing -> Done. uploads store registered over the resumable upload book; Stores and Http libraries at 100% line and branch
