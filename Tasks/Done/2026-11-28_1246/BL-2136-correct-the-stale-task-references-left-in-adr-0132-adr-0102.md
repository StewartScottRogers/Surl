---
id: BL-2136
title: Correct the stale task references left in ADR-0132, ADR-0102 and the decisions index
priority: Low
assignee: Claude
pipeline: docs
depends-on: [BL-2129]
touches: [Documentation/Planning/Decisions/ADR-0132-how-the-account-book-changes-while-the-server-runs.md, Documentation/Planning/Decisions/ADR-0102-what-the-mail-file-message-and-group-options-mean-to-the-shared-stores.md, Documentation/Planning/Decisions/README.md]
requirement: none
created: 2026-11-28
completed: 2026-11-28
---
# BL-2136 — Correct the stale task references left in ADR-0132, ADR-0102 and the decisions index

## Goal

What ADR-0132, ADR-0102 and the decisions index say about which tasks build what, and what is not yet built, is true.

## Context

Noticed while working BL-2133 on 2026-11-28, outside the places that task listed.

- `Documentation/Planning/Decisions/README.md`: the ADR-0132 row says "code by BL-1863 to BL-1859", a backwards
  range. ADR-0132 amendment 5 was built and documented by BL-1859 to BL-1866.
- ADR-0132 amendment 2 says "The code follows in BL-1602 ... and BL-1603", both done.
- ADR-0132 amendment 3 says the XML documents, `CLAUDE.md` and README "are BL-1841's to correct"; BL-1841 is done.
- Once BL-2129 is done: ADR-0102's two "not yet built (BL-2129)" statements and row 7 of the status table in
  ADR-0132 amendment 5 go stale.

## Acceptance criteria

- [x] The decisions index's ADR-0132 row names its building tasks with no backwards range.
- [x] ADR-0132 amendments 2 and 3 say, with a date, whether the work they name is done.
- [x] ADR-0102 and ADR-0132 amendment 5 say of the empty mail view what the code does after BL-2129.

## Notes

- 2026-11-28: Edited the three files directly rather than through `align-and-document`: five short passages. The
  index row now reads "built and documented by BL-1859 to BL-1866", as amendment 5's status line does.
- 2026-11-28: Checked in the source, not run: the `/v1/bearer-token` routes and the account tools' empty `user`
  (amendment 2); the snapshot wording in `AccountBook`, `AccountSnapshot`, `SurlSnapshot`, the library's `CLAUDE.md`
  and `Surl.Api`'s README (amendment 3); `MailboxStore.ViewFor`, `AddOwner`, `RetireOwner` and
  `ComposedStores.RemoveAccount` (row 7).
- 2026-11-28: BL-2134 had already replaced ADR-0102's two "not yet built (BL-2129)" statements. The one change left
  there was the header's "is to admit no one", which worded the built rule as intent.
- 2026-11-28: Eight other index rows, and text in ADR-0051 and ADR-0148, have backwards task ranges, which this
  task's criteria do not cover: filed BL-2160, and BL-2161 for `task-board.ps1 dedupe`, which made at least one of
  them (commit `84e941e67`). No new decision, so no new ADR.
- 2026-11-28: `dotnet build` clean (0 warnings); fast tests: 83 assemblies passed, 30945 passed, 3 skipped. The
  change is Markdown only, so `dotnet format` was not run.

## Log

- 2026-11-28: Created.
- 2026-11-28: Backlog -> Doing.
- 2026-11-28: Doing -> Done. ADR-0132, ADR-0102 and the ADR-0132 index row say truly which tasks built what and what a removed name's mail view holds
