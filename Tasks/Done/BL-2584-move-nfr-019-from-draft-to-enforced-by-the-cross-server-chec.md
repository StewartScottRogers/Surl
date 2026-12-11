---
id: BL-2584
title: Move NFR-019 from Draft to Enforced by the cross-server check (ADR-0207, last step)
priority: Normal
assignee: Claude
pipeline: docs
depends-on: [BL-2576, BL-2577, BL-2578, BL-2579, BL-2580, BL-2581, BL-2582, BL-2583, BL-2585, BL-2595, BL-2596, BL-2597, BL-2598, BL-2599, BL-2602]
touches: [Documentation/Product/Requirements.md]
requirement: NFR-019
created: 2026-12-10
completed: 2026-12-11
---
# BL-2584 — Move NFR-019 from Draft to Enforced by the cross-server check (ADR-0207, last step)

## Goal

NFR-019's row in `Requirements.md` says `Enforced by` the cross-server check instead of `Draft`.

## Context

Last step of ADR-0207. ADR-0207 (`Documentation/Planning/Decisions/ADR-0207-the-cross-server-check-of-what-a-peer-may-learn.md`), NFR-019 in `Documentation/Product/Requirements.md`, ADR-0006 section 3 and Amendment 9. It runs when every layer is built: the source scan (BL-2577), the coverage table (BL-2578) and each family (BL-2579 to BL-2583, BL-2585), so the table has no `KnownGaps` row left.

## Acceptance criteria

- [x] `KnownGaps` in `PeerDisclosureCoverageTests` and `KnownHits` in `PeerDisclosureSourceScanTests` are empty, checked by reading both files.
- [x] NFR-019 in `Documentation/Product/Requirements.md` reads `Enforced by` and names `PeerDisclosureSourceScanTests` and `PeerDisclosureCoverageTests`, in the form NFR-017's row uses; `Draft [waits on a check ...]` is gone.
- [x] Any other document that says NFR-019 waits on a check (grep `NFR-019` and `waits on a check`) is corrected in the same change.
- [x] `dotnet build -warnaserror` is clean; no `.cs` file changes.

## Notes

## Log

- 2026-12-10: Created.
- 2026-12-10: Now also depends on BL-2595 to BL-2599, the source-scan KnownHits fixes BL-2577 filed; NFR-019 is not enforced while KnownHits holds rows.
- 2026-12-11: Now also depends on BL-2602; the source scan cannot see exception text moved into properties and helpers, so NFR-019 is not enforced until that is closed.
- 2026-12-11: Backlog -> Doing.
- 2026-12-11: Doing -> Done. NFR-019 now reads Enforced by PeerDisclosureSourceScanTests and PeerDisclosureCoverageTests; KnownHits and KnownGaps empty
