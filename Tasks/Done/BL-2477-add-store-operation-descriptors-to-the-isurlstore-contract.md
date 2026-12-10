---
id: BL-2477
title: Add store operation descriptors to the ISurlStore contract
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2467, BL-2499]
touches: [Foundation/Surl.Protocol.Abstractions.UnitLibrary/ISurlStore.cs, Foundation/Surl.Protocol.Abstractions.UnitLibrary/StoreOperationKind.cs, Foundation/Surl.Protocol.Abstractions.UnitLibrary/StoreArgumentType.cs, Foundation/Surl.Protocol.Abstractions.UnitLibrary/StoreArgument.cs, Foundation/Surl.Protocol.Abstractions.UnitLibrary/StoreOperation.cs, Foundation/Surl.Protocol.Abstractions.UnitLibrary/StoreArgumentValue.cs, Foundation/Surl.Protocol.Abstractions.UnitLibrary/StoreArgumentValues.cs, Foundation/Surl.Protocol.Abstractions.UnitLibrary/StoreArgumentException.cs, Foundation/Surl.Protocol.Abstractions.UnitLibrary/StoreNotFoundException.cs, Foundation/Surl.Protocol.Abstractions.UnitLibrary/StoreOperationRefusedException.cs, Foundation/Surl.Protocol.Abstractions.UnitLibrary/CLAUDE.md, Foundation/Surl.Protocol.Abstractions.UnitTests/StoreArgumentValuesTests.cs, Foundation/Surl.Protocol.Abstractions.UnitTests/StoreOperationContractTests.cs, Foundation/Surl.Protocol.Abstractions.UnitTests/RecordingStoreResultWriter.cs]
requirement: FR-061
created: 2026-12-09
completed: 2026-12-09
---
# BL-2477 — Add store operation descriptors to the ISurlStore contract

## Goal

An `ISurlStore` describes its seed, read and list operations as data: each has a name, a kind, typed arguments and a
handler whose result is written through a member writer, so a host can serve any store without knowing it.

## Context

ADR-0200 decision 5 gives the types: operation descriptor, argument descriptor and argument types, argument values,
result writer, and how `ISurlStore` exposes its operations. The model for writing a result without reflection is
`ISurlEventMemberWriter` (`Text`, `Number`, `Flag`, `Choice`, `Bytes`) with `SurlEvent.WriteMembers` (ADR-0171).
Bytes are bounded as ADR-0164 decision 2 bounds reads. Argument checking (missing required, wrong type, unknown
argument) is part of the descriptor, with the refusal type ADR-0200 names, so every host refuses alike.

A seed never consults the fault plan and publishes `Seeded`, a read publishes nothing (ADR-0124 decision 3,
ADR-0164 decision 3). These are written into the contract's XML docs as obligations on an implementation.

## Acceptance criteria

- [x] The descriptor types and the `ISurlStore` member exist in `Foundation/Surl.Protocol.Abstractions.UnitLibrary` with the signatures ADR-0200 decision 5 gives.
- [x] Tests show argument checking refuses a missing required argument, a wrong-typed one and an unknown one, each with the refusal ADR-0200 names, and accepts a valid set.
- [x] A test with a test-only store's `list` operation shows its result written through a recording member writer as the expected sequence of members.
- [x] `ProtocolIsolationTests` still pass: no new reference.
- [x] `dotnet build Foundation/Surl.Protocol.Abstractions.UnitLibrary -warnaserror` is clean and the whole solution builds.
- [x] Fast tests pass and `Measure-CodeQuality.ps1` reports 100% line and branch coverage for the library, with no test needing `TestCategory=Integration`.

## Notes

- No upstream curl measurement applies.
- Stand-in: "Configuration as data": one description of a store's operations serves every host.

## Log

- 2026-12-09: Created.
- 2026-12-09: ADR-0200 decision 5 (BL-2460): the types are `StoreOperationKind`, `StoreArgumentType` (`Text`, `Integer`, `Flag`, `Bytes`), `StoreArgument`, `StoreOperation`, `StoreArgumentValue`, `StoreArgumentValues` (`Check`, `Parse`), `IStoreResultWriter`, `JsonStoreResultWriter`, `StoreArgumentException`, `StoreNotFoundException` and `StoreOperationRefusedException`; `Operations` is added to `ISurlStore` as a default member returning an empty list, so no implementation breaks.
- 2026-12-09: Reshaped for parallelism (coordinator request 2026-12-09): `IStoreResultWriter` and `JsonStoreResultWriter` split out to BL-2499, which this now depends on (`StoreOperation.RunAsync` takes an `IStoreResultWriter`); that keeps this task near one run's size and lets the writer start at once. Touches narrowed from the two `Surl.Protocol.Abstractions` projects to its new files (one public type per file), `ISurlStore.cs` (the `Operations` default member), the project's `CLAUDE.md` (document the BL-2499 writer there too) and its new test files; criterion 3's recording writer is the new test file `RecordingStoreResultWriter.cs`.
- 2026-12-09: Backlog -> Doing.
- 2026-12-09: Doing -> Done. ISurlStore.Operations and the store operation descriptors, argument checking and refusal types exist, covered 100%
