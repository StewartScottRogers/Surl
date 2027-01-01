---
id: BL-3270
title: Fail a test when surl --aihelp security leaves out an option of its own table
priority: Low
assignee: Claude
pipeline: direct
depends-on: []
touches: [Application/Surl.Cli.Help.UnitTests]
requirement: none
created: 2027-01-01
completed:
---
# BL-3270 — Fail a test when surl --aihelp security leaves out an option of its own table

## Goal

A test fails when an option in the `security` page's table is not named in that page's text.

## Context

BL-3256 (audit finding AF-0024) found 14 options in the table that the text did not account for; no test would catch the next one. Start at `Application/Surl.Cli.Help.UnitTests` and `AiHelpProse.Security.cs`.

## Acceptance criteria

- [ ] The test fails when one option's sentence is removed from the page's text, and passes as the text is now.
- [ ] `dotnet build` and the fast tests pass.

## Notes

## Log

- 2027-01-01: Created.
