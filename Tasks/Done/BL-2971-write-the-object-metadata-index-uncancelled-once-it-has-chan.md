---
id: BL-2971
title: Write the object metadata index uncancelled once it has changed in memory
priority: Normal
assignee: Claude
pipeline: feature
depends-on: []
touches: [Foundation/Surl.Content.UnitLibrary/ObjectMetadataIndex.cs, Foundation/Surl.Content.UnitTests/ObjectMetadataIndexTests.cs, Foundation/Surl.Content.UnitTests/UnitTestFaultInjectingContentFileSystem.cs, Foundation/Surl.Content.UnitLibrary/CLAUDE.md]
requirement: none
created: 2026-12-22
completed: 2026-12-22
---
# BL-2971 — Write the object metadata index uncancelled once it has changed in memory

## Goal

An object's metadata taken or forgotten in memory is in the index file even when shutdown cancels the exchange straight after.

## Context

Found by reading during BL-2969 (the mail store's form of this fault; BL-2951 and BL-2967 fixed the message bus's). `ObjectMetadataIndex` changes `entries` and then awaits `WriteIndexAsync(cancellationToken)` with the request's token (`StoreEntryAsync`, `ForgetFolderObjectAsync`, `ReadAsync` and the other callers of `WriteIndexAsync`). A shutdown between the two leaves the change in memory only, and the `StoreChangedEvent` after the write is not published. No test shows it yet. Save with `CancellationToken.None`; waiting for the lock and hashing may still be cancelled, and what a failed write returns stays as it is.

## Acceptance criteria

- [x] A no-network unit test cancels once the entry is in memory, loads the index again from its files and finds the change, for storing and for forgetting.

## Notes

- Proved by failing tests first (all three threw `OperationCanceledException` out of the index's write): `ObjectMetadataIndexTests.StoreAsync_CancelledOnceTheEntryIsInMemory_...`, `ForgetFolderObjectAsync_CancelledOnceTheEntryIsForgotten_...`, `ReadAsync_CancelledOnceTheComputedETagIsInMemory_...`.
- `WriteIndexAsync` takes no token now, so no caller can repeat the fault. Waiting for the lock and hashing are still cancelled.
- Coverage of Surl.Content.UnitLibrary: no failing member (100% line and branch).

### Audit of the rest of the production code (read-only, 2026-12-22): no real gap, nothing filed

| State changed in memory and kept on disk | How it is written | Verdict |
|---|---|---|
| Object metadata index | no token | fixed here |
| Message bus (all messaging servers, Redis pub/sub, STOMP and WAMP over WebSocket, seeding) | every `SaveChangesAsync` call passes `CancellationToken.None` | fine (BL-2951, BL-2955, BL-2967) |
| AMQP 0 exchange table | takes no token | fine |
| Mail store (SMTP, IMAP, POP3, seeding) | every `SaveChangesAsync` call passes `CancellationToken.None` | fine (BL-2969) |
| Bus load at start (`MessageBus.LoadAsync`'s save, `MessageBusStoreRegistration`'s write-back) | start token | not this fault: copies or redeclares what disk and configuration already hold; nothing a client was told is lost |
| Content files, uploads, OCI `index.json` | disk is the state; upload cut off part-way is excluded | not this fault |
| LDAP directory, Redis keyspace, DNS zones, accounts, WebDAV locks and properties, resumable and multipart uploads, scripted stores | never written back to disk | not applicable |
| Cookies, HSTS, alt-svc | no server persists any | not applicable |

A server that writes a content file and is cancelled while waiting for the index's lock keeps the file without its metadata; memory did not change, so memory and disk agree.

## Log

- 2026-12-22: Created.
- 2026-12-22: Backlog -> Doing.
- 2026-12-22: Doing -> Done. The object metadata index is written and its change published even when shutdown cancels the exchange; audit found no other such gap
