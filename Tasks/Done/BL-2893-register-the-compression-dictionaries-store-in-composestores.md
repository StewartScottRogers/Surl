---
id: BL-2893
title: Register the compression_dictionaries store in ComposeStores
priority: Normal
assignee: Claude
pipeline: direct
depends-on: [BL-2671, BL-2834]
touches: [Application/Surl.Composition.UnitLibrary/SurlServerComposition.Stores.cs, Application/Surl.Composition.UnitTests/CompressionDictionaryStoreCompositionTests.cs, Application/Surl.Composition.UnitLibrary/CLAUDE.md]
requirement: none
created: 2026-12-12
completed: 2026-12-12
---
# BL-2893 — Register the compression_dictionaries store in ComposeStores

## Goal

An instance that serves `http`, `https` or HTTP/3 holds the `compression_dictionaries` store, so `--seed 'compression_dictionaries:add_dictionary;path=/d.bin'` and every host's store operations reach the rules its HTTP servers read.

## Context

BL-2834 built `CompressionDictionaryStoreRegistration.For(rules, events)` in `Surl.Composition.Stores` over `CompressionDictionaryRules` (now mutable: `Add`, `Remove`, `Reset`, `TakeSnapshot`, `ListAsync`, `RecordUse`, `UseRecorded`), and the HTTP handler records each `Used` and `Missed` answer in it. Composition does not yet make the rules or register the store: BL-2671 makes the instance's one `CompressionDictionaryRules` from `--compression-dictionary` (always, empty without the option, as `ServerSentEventStreams` is) and sets it on `HttpProtocolServer.CompressionDictionaries` and `Http3ProtocolServer.CompressionDictionaries`; this task adds `registry.AddBuiltIn(CompressionDictionaryStoreRegistration.For(rules, instruments.Events))` in `ComposeStores` beside `ServerSentEventStoreRegistration.For`, for a served `http`, `https` or HTTP/3 listen URL, and the store's place in `BuiltInStoreOrder`/dependencies (content store first). The store name is `compression_dictionaries` (snake_case; ADR-0214 Amendment 3).

## Acceptance criteria

- [x] A started instance serving `http` lists `compression_dictionaries` among its stores with its four operations (test in `Surl.Composition.UnitTests`).
- [x] A rule added through `add_dictionary` is the rule the HTTP server answers with `Use-As-Dictionary`, and a `dcz` answer is read back through `read_uses` (test).
- [x] Rules from `--compression-dictionary` survive a reset; an added rule without `keep_on_reset` does not (test).
- [x] `Application/Surl.Composition.UnitLibrary/CLAUDE.md` says where the store is registered.
- [x] `dotnet build -warnaserror` is clean and the fast tests pass.

## Notes

## Log

- 2026-12-12: Created.
- 2026-12-12: Backlog -> Doing.
- 2026-12-12: Doing -> Done. compression_dictionaries store registered in ComposeStores for http/https instances
