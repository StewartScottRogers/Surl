---
id: BL-2477
title: Add store operation descriptors to the ISurlStore contract
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2467]
touches: [Foundation/Surl.Protocol.Abstractions.UnitLibrary, Foundation/Surl.Protocol.Abstractions.UnitTests]
requirement: FR-061
created: 2026-12-09
completed:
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

- [ ] The descriptor types and the `ISurlStore` member exist in `Foundation/Surl.Protocol.Abstractions.UnitLibrary` with the signatures ADR-0200 decision 5 gives.
- [ ] Tests show argument checking refuses a missing required argument, a wrong-typed one and an unknown one, each with the refusal ADR-0200 names, and accepts a valid set.
- [ ] A test with a test-only store's `list` operation shows its result written through a recording member writer as the expected sequence of members.
- [ ] `ProtocolIsolationTests` still pass: no new reference.
- [ ] `dotnet build Foundation/Surl.Protocol.Abstractions.UnitLibrary -warnaserror` is clean and the whole solution builds.
- [ ] Fast tests pass and `Measure-CodeQuality.ps1` reports 100% line and branch coverage for the library, with no test needing `TestCategory=Integration`.

## Notes

- No upstream curl measurement applies.
- Stand-in: "Configuration as data": one description of a store's operations serves every host.

## Log

- 2026-12-09: Created.
- 2026-12-09: ADR-0200 decision 5 (BL-2460): the types are `StoreOperationKind`, `StoreArgumentType` (`Text`, `Integer`, `Flag`, `Bytes`), `StoreArgument`, `StoreOperation`, `StoreArgumentValue`, `StoreArgumentValues` (`Check`, `Parse`), `IStoreResultWriter`, `JsonStoreResultWriter`, `StoreArgumentException`, `StoreNotFoundException` and `StoreOperationRefusedException`; `Operations` is added to `ISurlStore` as a default member returning an empty list, so no implementation breaks.
