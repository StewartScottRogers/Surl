---
id: BL-2601
title: Make the peer-disclosure coverage table name each test class by project, not by class name alone
priority: Low
assignee: Claude
pipeline: feature
depends-on: [BL-2585]
touches: [Application/Surl.Composition.UnitTests/PeerDisclosureCoverageTests.cs]
requirement: NFR-019
created: 2026-12-10
completed: 2026-12-11
---
# BL-2601 — Make the peer-disclosure coverage table name each test class by project, not by class name alone

## Goal

Each `Checked` row in the peer-disclosure coverage table names the test project as well as the class, and the coverage test fails when that project loses its class.

## Context

ADR-0207 layer 2 (`Application/Surl.Composition.UnitTests/PeerDisclosureCoverageTests.cs`) checks that every class named in `Checked` exists and mentions `PlantedPeerSecrets`. The family lanes BL-2579 to BL-2585 all named their classes `PeerDisclosureTests`, one per `.UnitTests` project. `EveryCheckedTestClass_ExistsInATestProject` finds a class by name alone, so deleting one project's class still passes as long as another project has a class of that name. BL-2581 reported this on 2026-12-10. It depends on BL-2585 because that is the last family lane editing the table.

## Acceptance criteria

- [x] Every `Checked` row names the `.UnitTests` project (or projects) that hold its disclosure tests, together with the class name.
- [x] The coverage tests check that the named class exists in each named project and that the file mentions `PlantedPeerSecrets`. Deleting one project's `PeerDisclosureTests` makes a test fail, and a new test pins that.
- [x] `dotnet test` on `Surl.Composition.UnitTests` passes, and the whole fast suite is green.

## Notes

## Log

- 2026-12-10: Created.
- 2026-12-11: Backlog -> Doing.
- 2026-12-11: Doing -> Done. each Checked row names its .UnitTests projects; the coverage tests fail when a project loses its PeerDisclosureTests class
