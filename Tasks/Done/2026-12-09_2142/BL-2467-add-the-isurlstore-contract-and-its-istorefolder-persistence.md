---
id: BL-2467
title: Add the ISurlStore contract and its IStoreFolder persistence seam
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2461]
touches: [Foundation/Surl.Protocol.Abstractions.UnitLibrary/ISurlStore.cs, Foundation/Surl.Protocol.Abstractions.UnitLibrary/IStoreFolder.cs, Foundation/Surl.Protocol.Abstractions.UnitLibrary/StoreSnapshot.cs, Foundation/Surl.Protocol.Abstractions.UnitLibrary/StoreLoadContext.cs, Foundation/Surl.Protocol.Abstractions.UnitLibrary/StoreLoadException.cs, Foundation/Surl.Protocol.Abstractions.UnitLibrary/StoreAgreement.cs, Foundation/Surl.Protocol.Abstractions.UnitLibrary/InMemoryStoreFolder.cs, Foundation/Surl.Protocol.Abstractions.UnitLibrary/CLAUDE.md, Foundation/Surl.Protocol.Abstractions.UnitTests/InMemoryStoreFolderTests.cs, Foundation/Surl.Protocol.Abstractions.UnitTests/SurlStoreContractTests.cs]
requirement: FR-061
created: 2026-12-09
completed: 2026-12-09
---
# BL-2467 — Add the ISurlStore contract and its IStoreFolder persistence seam

## Goal

`Surl.Protocol.Abstractions` exposes the public `ISurlStore` contract (name, declared dependencies, reset, snapshot
with its restore and byte count, load and save) and the `IStoreFolder` seam a store persists through, with an
in-memory `IStoreFolder` for tests.

## Context

ADR-0200 decision 2 gives every member's signature. This task adds the contract and its test double only. No
store implements it yet (BL-2469, BL-2472). The shape to generalise is `ComposedStoreRegistration`
(`Application/Surl.Composition.UnitLibrary/ComposedStoreRegistration.cs`): a reset delegate, and a snapshot
delegate given the bytes still free under `MaxSnapshotBytes` that returns a `TakenSnapshot` carrying its own
restore. A refusal is an `InvalidOperationException`.

`IStoreFolder` is rooted at `<data directory>/.surl/<name>` by the composition and must not reference
`Surl.Content` (`Surl.Protocol.Abstractions` references no horizontal library). It has the operations ADR-0200
lists, for example opening a file for read, writing one through a temporary name, and listing. Add an
`InMemoryStoreFolder` beside `InMemoryConnection` for tests. Store operation descriptors come later
(BL-2477).

## Acceptance criteria

- [x] `ISurlStore`, `IStoreFolder` and their result types exist in `Foundation/Surl.Protocol.Abstractions.UnitLibrary` with the signatures ADR-0200 decision 2 gives, each with XML docs.
- [x] `InMemoryStoreFolderTests` cover every `InMemoryStoreFolder` member, including a read of a missing file and a write that replaces an existing one.
- [x] A contract test with a small test-only `ISurlStore` shows a snapshot taken, the store changed, and the restore returning the store to the snapshot's content.
- [x] `Surl.Protocol.Abstractions.UnitTests`' `ProtocolIsolationTests` still pass: the library references nothing new.
- [x] `dotnet build Foundation/Surl.Protocol.Abstractions.UnitLibrary -warnaserror` is clean and the whole solution builds.
- [x] Fast tests pass and `Measure-CodeQuality.ps1` reports 100% line and branch coverage for the library, with no test needing `TestCategory=Integration`.

## Notes

- No upstream curl measurement applies.
- Stand-in: the contract a SQL, document, git, calendar, chat or time-series store implements to be seeded,
  reset, snapshotted, restored and persisted like the built-ins.

## Log

- 2026-12-09: Created.
- 2026-12-09: ADR-0200 decision 2 (BL-2460): `ISurlStore` has `Name`, `Dependencies`, `LoadsAfter`, `Agreements`, `FolderName`, `ResetAsync`, `TakeSnapshotAsync(long remainingBytes, ...)` returning `StoreSnapshot(long ByteCount, Func<CancellationToken, Task> RestoreAsync)`, `LoadAsync(StoreLoadContext, ...)` and `SaveAsync(IStoreFolder, ...)`, with default members `Instance => this` (`Operations` comes with BL-2477); also adds `StoreAgreement(StoreName Partner, Func<CancellationToken, Task> AgreeAsync)`, `StoreLoadContext(IStoreFolder Folder, IStoreFolder StateRoot)` and `StoreLoadException(filePath, reason)`; `IStoreFolder` has `IsDurable`, `Description`, `OpenReadAsync`, `WriteReplacingAsync`, `DeleteAsync` and `ListAsync`, with relative `/`-separated paths and `ArgumentException` for a path that leaves it.
- 2026-12-09: Reshaped for parallelism (coordinator request 2026-12-09): touches narrowed from the two `Surl.Protocol.Abstractions` projects to its new files (one public type per file), the project's `CLAUDE.md` and two new test files, so it runs beside BL-2490 and BL-2499 in the same project. The contract test goes in `SurlStoreContractTests.cs`. Depends on BL-2461 only: `ISurlStore.Name` is a `StoreName`.
- 2026-12-09: Backlog -> Doing.
- 2026-12-09: Doing -> Done. ISurlStore, IStoreFolder, StoreSnapshot, StoreLoadContext, StoreAgreement, StoreLoadException and InMemoryStoreFolder exist in Surl.Protocol.Abstractions with tests
