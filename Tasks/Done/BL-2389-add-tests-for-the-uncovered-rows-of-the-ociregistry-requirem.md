---
id: BL-2389
title: Add tests for the uncovered rows of the OciRegistry requirement matrix
priority: Normal
assignee: Claude
pipeline: direct
depends-on: []
touches: [Documentation/Conformance/Extended/OciRegistry.md, Protocols/FileTransfer/Surl.Extended.Protocol.OciRegistry.UnitTests]
requirement: none
created: 2026-12-04
completed: 2026-12-04
---
# BL-2389 — Add tests for the uncovered rows of the OciRegistry requirement matrix

## Goal

Every row of `Documentation/Conformance/Extended/OciRegistry.md` marked UNCOVERED names a passing test that exercises it.

## Context

Found by BL-2380 (2026-12-04), which replaced task IDs with test names in the matrix's "Covered by" column and could find no test for these rows (their cells say UNCOVERED and name this task):
- `OCI:Surl-Store-2`: `index.json` rewritten whole through a temporary file, one writer per repository.
- `OCI:Surl-Store-4`: pushed content survives a restart under `--directory`.
- `OCI:Surl-Store-8`: upload staging location and removal of stale `oci-` staging at start. The row says `.surl/objects/uploads/oci-<id>/`, but `OciRepository.OpenUploadAsync` stages at `<name>/blobs/oci-upload-<id>`; decide which is right (ADR-0115), fix the row or the code, then test it.
- `OCI:Surl-PullManifests-1`: `Accept` never converts or refuses; no pull test sends `Accept`.
- `OCI:Surl-Tls-1`: the TLS-SRP route for `oci` has no test.

Tests go in `Surl.Extended.Protocol.OciRegistry.UnitTests` (or `Surl.Composition.UnitTests` for TLS-SRP and restart).

## Acceptance criteria

- [x] Each of the five rows above has a passing test, named in its "Covered by" cell with its UNCOVERED text removed.
- [x] The `OCI:Surl-Store-8` discrepancy between the row and `OciRepository` is resolved and recorded.

## Notes

OCI:Surl-Store-8: the code is right and the row was wrong. ADR-0130 decision 1 stages at <repository>/blobs/oci-upload-<id> (hidden .surl-upload-<guid> file) because the store refuses writes under /.surl, and decision 3 has no start-up sweep. The row is fixed to say so. Tests: OciStoreRowsTests (8 cases) in the OciRegistry tests and one SRP test in Surl.Composition.UnitTests. The harness gained RestartServer; the counting file system records ReplacingMoves.

## Log

- 2026-12-04: Created.
- 2026-12-04: Backlog -> Doing.
- 2026-12-04: Doing -> Done. Five UNCOVERED OciRegistry rows now name passing tests; Store-8 row corrected to ADR-0130
