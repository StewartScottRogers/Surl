---
id: BL-2440
title: List only real objects ending in the delimiter under includeTrailingDelimiter in the GCS JSON listing
priority: High
assignee: Claude
pipeline: feature
depends-on: []
touches: [Protocols/FileTransfer/Surl.Extended.Protocol.GoogleCloudStorage.UnitLibrary, Protocols/FileTransfer/Surl.Extended.Protocol.GoogleCloudStorage.UnitTests, Documentation/Conformance/Extended/GoogleCloudStorage-Json.md]
requirement: none
created: 2026-12-06
completed: 2026-12-06
---
# BL-2440 — List only real objects ending in the delimiter under includeTrailingDelimiter in the GCS JSON listing

## Goal

With `delimiter` and `includeTrailingDelimiter=true`, the GCS JSON objects.list returns in `items` only objects that exist and whose names end in exactly one instance of the delimiter after `prefix`; it invents no item for a prefix that no such object backs.

## Context

BL-2439 (commit `7cad65627`, ADR-0148 amendment 4) built `includeTrailingDelimiter` from recollection, without reading Google's reference, and made it add a synthetic zero-length item (empty-body MD5 and CRC-32C, `application/octet-stream`, generation and times from `reply.Now`) for every common prefix. A client therefore sees objects that do not exist.

The reference, https://docs.cloud.google.com/storage/docs/json_api/v1/objects/list (read 2026-12-06), says that when `includeTrailingDelimiter` is true, objects "that end in exactly one instance of `delimiter`" have "their metadata included in `items[]`", in addition to the truncated name in `prefixes[]`. `prefixes[]` holds "truncated object names for objects whose names contain `delimiter`". Nothing creates items for prefixes; both lists derive from existing objects.

In Surl an object whose name ends in `/` can exist as a folder object, which the XML API stores in the index. BL-2439 noted that the JSON listing passes an empty folder-object dictionary, so such objects are not listed in JSON today. Start at `GcsTrailingDelimiterObjects.cs`, `GcsJsonRequestAnswerer` and `GcsJsonListRequest` in `Protocols/FileTransfer/Surl.Extended.Protocol.GoogleCloudStorage.UnitLibrary`.

Remove the synthetic items. Under the flag, add to `items` each real object (a folder object or a stored file) named `<prefix>...<delimiter>` that ends in exactly one delimiter after `prefix`, with its real metadata. Without the flag, such an object appears only in `prefixes`. Keep BL-2439's paging rule: a name in both lists counts once toward `maxResults`, and the page token resumes without repeating or skipping. Production code is in scope here.

## Acceptance criteria

- [x] No item is returned for a prefix that no existing object of that exact name backs; the two BL-2439 tests are changed to assert this.
- [x] A test stores a real object named `2026/` (and `2026/x`), lists with `delimiter=/&includeTrailingDelimiter=true`, and gets `2026/` in `prefixes` and the real `2026/` object, with its own metadata, in `items`; without the flag it is in `prefixes` only.
- [x] Paging with `maxResults=1` over such a listing neither repeats nor skips a name.
- [x] ADR-0148 gets an amendment that corrects amendment 4 and quotes the reference, marked "Decided by Claude under Stewart's delegation".
- [x] `GCSJ:ObjectsList-2` in `Documentation/Conformance/Extended/GoogleCloudStorage-Json.md` says what is built and cites the tests.
- [x] `Measure-CodeQuality.ps1 -Library Surl.Extended.Protocol.GoogleCloudStorage.UnitLibrary` reports 0 failing members.
- [x] `dotnet build` is clean and `dotnet test --filter "TestCategory!=Integration"` is green.

## Notes

## Log

- 2026-12-06: Created.
- 2026-12-06: Backlog -> Doing.
- 2026-12-06: Doing -> Done. includeTrailingDelimiter now lists only real objects named as a prefix; synthetic items removed (ADR-0148 amendment 5)
