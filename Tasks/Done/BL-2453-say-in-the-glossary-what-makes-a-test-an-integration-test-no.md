---
id: BL-2453
title: Say in the glossary what makes a test an integration test now that loopback socket tests are fast
priority: low
assignee: Claude
pipeline: docs
depends-on: []
touches: [Documentation/Wiki/Glossary.md]
requirement: none
created: 2026-12-07
completed: 2026-12-07
---
# BL-2453 — Say in the glossary what makes a test an integration test now that loopback socket tests are fast

## Goal

The glossary's "integration test" entry describes which tests are marked `[TestCategory("Integration")]` today.

## Context

`Documentation/Wiki/Glossary.md` line 321 says an integration test is one that "starts a real process or opens a real socket". Since BL-2401, `Surl.Networking`'s loopback socket tests run as fast tests, so the entry no longer matches the code. Found by the 2026-12-07 coverage audit. Check how `[TestCategory("Integration")]` is actually used across the `*.UnitTests` projects (for example, tests that run pinned upstream curl, the Curl port client, or `surl` as a process), and word the entry from that.

## Acceptance criteria

- [x] The glossary entry for "integration test" is true of every test marked `[TestCategory("Integration")]`, and does not cover fast loopback socket tests such as `Surl.Networking`'s.
- [x] No other glossary entry changes.

## Notes

## Log

- 2026-12-07: Created.
- 2026-12-07: Backlog -> Doing.
- 2026-12-07: Doing -> Done. Glossary integration-test entry reworded from how the Integration category is used: disk, DNS, TLS, pinned curl, slow vectors; fast loopback socket tests are fast tests.
