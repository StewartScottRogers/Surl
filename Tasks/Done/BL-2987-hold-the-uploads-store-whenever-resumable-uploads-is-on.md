---
id: BL-2987
title: Hold the uploads store whenever --resumable-uploads is on
priority: High
assignee: Claude
pipeline: direct
depends-on: []
touches: [Application/Surl.Composition.UnitLibrary, Application/Surl.Composition.Stores.UnitLibrary, Application/Surl.Cli.Help.UnitLibrary/AiHelpProse/AiHelpProse.Http.cs]
requirement: none
created: 2026-12-24
completed: 2026-12-24
---
# BL-2987 — Hold the uploads store whenever --resumable-uploads is on

## Goal

A test can seed, list and reset resumable uploads, as `surl --aihelp http` says.

## Context

Surly's report 1 (https://github.com/StewartScottRogers/Surly/blob/master/Documentation/Bug-Reports/2026-12-24T0844-Surl-bug-report.md). Reproduced on preview.32 on 2026-12-24: `surl --seed 'uploads:seed_upload' --allow-uploads --allow-anonymous --resumable-uploads http://127.0.0.1:18470/` answers `--seed uploads:seed_upload: no store named 'uploads' is held by this instance`. `SurlServerComposition.ControlledUploads` adds `ResumableUploadStoreRegistration` when `services.ResumableUploads` is not null, so find why it is not held here (ADR-0221 decision 8). Surly says the control endpoint gives the same answer.

## Acceptance criteria

- [x] A test that failed before the fix shows the `uploads` store held with `--resumable-uploads` and an `http` listen URL, through `--seed` and through the control endpoint.
- [x] A seeded upload is listed, resumed by a `PATCH` and removed by a reset.
- [x] Without the option and without an object server there is still no `uploads` store.
- [x] New and changed code has 100% line and branch coverage, measured before this box is ticked.

## Notes

- Cause: `SameNameStores.Combine` built the joined `uploads` store without its parts' operations. With extensions on (the default) the S3, Azure, GCS and OCI upload entries are always composed, so the resumable entry was always joined and its operations were lost; `DescribeStores` then left `uploads` out. The older tests composed without extensions, so the resumable entry was alone and kept them.
- Fix: `Combine` keeps the operations of every part, in order.
- Tests: `SurlServerCompositionTests.ResumableUploadsStore.cs` (two tests, both failed before the fix) and `SameNameStoresTests`. "Without the option and without an object server" is the existing `ComposeAsync_HttpWithUploadsButNotResumableUploads_IsAsBefore` and `ComposeAsync_WithoutAnS3ListenUrl_RegistersNoUploadsStore`. Without the option but with the object servers, the instance still has their `uploads` store, which has no operations, as before.
- Coverage measured: `Measure-CodeQuality.ps1 -Library Surl.Composition.Stores.UnitLibrary`, 100% line and 100% branch, 0 failing members (the only production code changed).

## Log

- 2026-12-24: Created.
- 2026-12-24: Backlog -> Doing.
- 2026-12-24: Doing -> Done. The uploads store is held with --resumable-uploads beside the object servers, through --seed and the control endpoint
