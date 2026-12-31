---
id: BL-3067
title: Prove the stand-in requirements still marked draft and bring the quality rows up to date
priority: Normal
assignee: Claude
pipeline: feature
depends-on: []
touches: [Conformance/Surl.Conformance.UnitTests, Documentation/Product/Requirements.md, README.md]
requirement: FR-060
created: 2026-12-28
completed: 2026-12-28
---
# BL-3067 — Prove the stand-in requirements still marked draft and bring the quality rows up to date

## Goal

The requirements that make Surl a stand-in say `Proven by` tests that prove them, and no row or count in `Requirements.md` or `README.md` is out of date.

## Context

Found by the audit of 2026-12-28 in `Documentation/Product/Requirements.md`:

- FR-060 is `Draft`: no test with pinned upstream curl asserts a judged login on the event stream, nor that a full stream never blocks a server.
- FR-061 is `Draft`: no test proves reset, snapshot and restore for every store. Its text does not name the memcached items, which `Surl.Api` seeds since BL-3048.
- FR-063 and FR-064 are `Draft` because upstream curl has no part in them, though the table's rule allows only a test that runs it. Decide what proves an in-process requirement, write the rule down, and apply it. FR-064 needs the same answers from two runs with one seed over more than one protocol.
- NFR-002, NFR-003 and NFR-005 say the coverage gate has one green run or none. It has passed on every pull request to `master` since 272. It is still not a required check; making it one is Stewart's decision.
- `README.md` states its size as of 2026-11-26: 84 production projects, 83 test projects, 189 decision records.

## Acceptance criteria

- [x] A test with pinned upstream curl reads an accepted and a refused login from the event stream, without the secret, for at least three protocols.
- [x] A test with pinned upstream curl completes its transfers while a subscriber reads nothing and the stream is full.
- [x] A test seeds or fills, snapshots, changes, restores and resets every store kind the instance can hold, and fails when a store kind is added without it.
- [x] FR-060, FR-061, FR-063 and FR-064 say `Proven by`, or say exactly what is still missing.
- [x] The NFR rows and the README's figures are measured again and dated.

## Notes

- 2026-12-28: In-process rule decided in ADR-0236 and written above the functional table. FR-060, FR-061, FR-063 and FR-064 are `Proven by`.
- `StandInEveryStoreRecipeTests` is a fast test (no curl): it reads the store names from `StoreKind` and from every static `StoreName` of a Surl assembly, and the 25 it finds are all held by one instance.
- No defect in Surl found. FR-061 wrongly said a snapshot copies no upload: a resumable upload is copied (ADR-0221); the row now says so.
- ADR-0236 and the ADR index are outside `touches`.

## Log

- 2026-12-28: Created.
- 2026-12-28: Dependency on BL-3064 removed: it was there only because both edit `Requirements.md`, and BL-3064's edits have landed (its CI run is still going).
- 2026-12-28: Backlog -> Doing.
- 2026-12-28: Doing -> Done. FR-060, FR-061, FR-063 and FR-064 proven (ADR-0236); NFR rows and README figures measured again
