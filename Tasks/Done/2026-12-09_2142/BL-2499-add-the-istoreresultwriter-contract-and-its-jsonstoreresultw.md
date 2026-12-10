---
id: BL-2499
title: Add the IStoreResultWriter contract and its JsonStoreResultWriter
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2460]
touches: [Foundation/Surl.Protocol.Abstractions.UnitLibrary/IStoreResultWriter.cs, Foundation/Surl.Protocol.Abstractions.UnitLibrary/JsonStoreResultWriter.cs, Foundation/Surl.Protocol.Abstractions.UnitTests/JsonStoreResultWriterTests.cs]
requirement: FR-061
created: 2026-12-09
completed: 2026-12-09
---
# BL-2499 — Add the IStoreResultWriter contract and its JsonStoreResultWriter

## Goal

`Surl.Protocol.Abstractions` has the public `IStoreResultWriter` a store operation writes its result through, and
`JsonStoreResultWriter`, the one JSON writer every host shares, so the operation descriptors (BL-2477) and the hosts
(BL-2485, BL-2486, BL-2487) build on one result shape.

## Context

ADR-0200 decision 5 gives both signatures:
`IStoreResultWriter` with `Text(string name, string? value)`, `Number(string name, long value)`,
`Flag(string name, bool value)`, `Bytes(string name, ReadOnlyMemory<byte> value)`, `BeginList(string name)`,
`BeginItem()`, `EndItem()`, `EndList()`; and `public sealed class JsonStoreResultWriter(Utf8JsonWriter writer) : IStoreResultWriter`.
A result is a JSON object of the members the operation writes, in order, with snake_case names; `BeginList` opens an
array of objects, each item one object; a `Bytes` member is a base64 string. The model with no reflection is
`ISurlEventMemberWriter` (`Foundation/Surl.Protocol.Abstractions.UnitLibrary/ISurlEventMemberWriter.cs`). Bounding a
written `Bytes` member is each host's, as ADR-0200 decision 5 says, so the writer takes no bound. The writer writes
members into an object its caller has opened; whether it opens the object itself is this task's to decide and
state in its XML docs.

Split out of BL-2477 (coordinator request 2026-12-09) so it runs at once, beside BL-2461 and BL-2490: it needs no
other new type.

## Acceptance criteria

- [x] `IStoreResultWriter.cs` and `JsonStoreResultWriter.cs` exist in `Foundation/Surl.Protocol.Abstractions.UnitLibrary` with ADR-0200's signatures and XML docs on every member.
- [x] `JsonStoreResultWriterTests` show each member kind written (text, a null text, number, flag, bytes as base64), and a list of two items, each an object, giving the exact JSON bytes expected.
- [x] `ProtocolIsolationTests` still pass: the library references nothing new.
- [x] `dotnet build Foundation/Surl.Protocol.Abstractions.UnitLibrary -warnaserror` is clean and the whole solution builds.
- [x] Fast tests pass and `Measure-CodeQuality.ps1` reports 100% line and branch coverage for the library, with no test needing `TestCategory=Integration`.

## Notes

- No upstream curl measurement applies.
- Stand-in: "Configuration as data": one result shape for every host and every store.
- `touches` is narrowed to the three files so this runs beside the other `Surl.Protocol.Abstractions` tasks. Do not
  edit `Foundation/Surl.Protocol.Abstractions.UnitLibrary/CLAUDE.md`; BL-2477 documents the writer there.

## Log

- 2026-12-09: Created.
- 2026-12-09: Backlog -> Doing.
- 2026-12-09: Doing -> Done. IStoreResultWriter and JsonStoreResultWriter added to Surl.Protocol.Abstractions, tested
