---
id: BL-2521
title: Amend ADR-0200 for the store tasks built on 2026-12-09
priority: Normal
assignee: Claude
pipeline: docs
depends-on: []
touches: [Documentation/Decisions]
requirement: FR-061
created: 2026-12-09
completed: 2026-12-09
---
# BL-2521 — Amend ADR-0200 for the store tasks built on 2026-12-09

## Goal

ADR-0200 says what was built and how its decisions changed, so a reader of the ADR alone gets the store system as
it is.

## Context

Findings from the 2026-12-09 alignment audit:
- Header lines 26-27: "None is built on 2026-12-09" is false; most of BL-2461 to BL-2495 is built. The Work table's
  BL-2466 row ("deletes the bridge overloads") and BL-2462 row do not match those tasks.
- Decision 3, lines 205-227: the table shows `Dependencies` "none" for every built-in and says they declare none on
  purpose; the BL-2515 amendment reversed that but the table was not changed.
- No amendment yet for BL-2512 (every store loads through its own `LoadAsync`), BL-2514 (`SurlStartFailure.IsStoreRegistrationRefusal`
  replaces decision 4's text mapping), BL-2516 (an additional store may depend on any held built-in, `accounts` included),
  BL-2518 (surl-mcp names any held store). Decision 1, lines 94-96, still shows the `StoreKind` bridge overloads on
  `ComposedStores` and `IControlTarget` as live.
- The "Consequences" line that `ComposedStores` "shrinks to a runner ... aims at 400 lines" needs an outcome note.
- The ADR index row in `Documentation/Decisions/README.md` (if it carries a status) must match.

## Acceptance criteria

- [x] The header says which tasks built the decision, and the Work table's BL-2462 and BL-2466 rows match those tasks' titles.
- [x] Decision 3's table and bullet match the BL-2515 amendment, or are marked superseded by it.
- [x] One dated amendment each for BL-2512, BL-2514, BL-2516 and BL-2518, in the style of the BL-2515 amendment, each checked against the code.
- [x] Decision 1 no longer presents removed `StoreKind` overloads as live, and Consequences notes `ComposedStores`' size today.

## Notes

- An ADR's original decision text is kept; changes go in amendments or a "superseded by" mark, as the repository's other ADRs do.

## Log

- 2026-12-09: Created by the coordinator from the align-and-document audit of the store refactor.
- 2026-12-09: Backlog -> Doing.
- 2026-12-09: Delivered. Header, decision 1 bullet, decision 3 table and bullet, decision 5 surl-mcp sentence marked superseded or corrected; Work table rows BL-2462 and BL-2466 aligned; Consequences notes ComposedStores at 211 lines (1,028 with its 12 partials); amendments for BL-2512, BL-2514, BL-2516, BL-2518, each checked against the code. README row already says Accepted, unchanged. All criteria met.
- 2026-12-09: Doing -> Done. ADR-0200 amended: header, superseded marks, Work rows, Consequences outcome, and amendments for BL-2512, BL-2514, BL-2516, BL-2518
