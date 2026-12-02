---
id: BL-2288
title: Say in --aihelp and the manual how the control endpoint resets chosen stores
priority: Low
assignee: Claude
pipeline: feature
depends-on: [BL-2287]
touches: [Application/Surl.Cli.UnitLibrary, Application/Surl.Cli.UnitTests]
requirement: FR-061
created: 2026-11-29
completed: 2026-12-02
---
# BL-2288 — Say in --aihelp and the manual how the control endpoint resets chosen stores

## Goal

`surl --aihelp` and `surl --manual` say that `stores` names what the control endpoint resets, snapshots and restores,
and how to end a directory user's tokens with a content store on disk.

## Context

ADR-0195 (decisions 2 to 4, 6 and 8) and BL-2287. Two sentences stop being the whole story once BL-2287 lands: the
`--user-ldap` text in `AiHelpProse.cs` and `ManualText.cs` says a reset of the sessions is had through
`POST /v1/reset`, which with `--directory` or `--share` is refused and ends none. `POST /v1/reset?stores=sessions`
then ends them with disk too. The `control` topic's `AiHelpProse` paragraphs and the manual's text on `--control` are
where the key is described. Read the code BL-2287 built before writing; a surl-mcp and `Surl.Api` equivalent is not
part of this command line's help.

Stand-in: help text only; no store, event or fault changes.

## Acceptance criteria

- [x] The `control` `--aihelp` topic states the `stores` query key, its names, that absent means every store, that a store on disk refuses, and that naming one of `mail` and `accounts` keeps the two agreeing.
- [x] The `--user-ldap` text in `--aihelp` and the manual says `POST /v1/reset?stores=sessions` ends the tokens, with `--directory` or `--share` too.
- [x] Tests in `Surl.Cli.UnitTests` that pin these texts are updated and pass, the `AiHelpTextTests` completeness tests among them.
- [x] `dotnet build` is clean and the fast tests pass.

## Notes

- No new ADR: help text only, within ADR-0195. A `--aihelp control` paragraph and a manual sentence name the `stores` key, its 13 names, absent = all, 409 for a store on disk, and the mail/accounts agreement. Verified: build clean, Cli tests 2065 passed.

## Log

- 2026-11-29: Created.
- 2026-12-02: Backlog -> Doing.
- 2026-12-02: Doing -> Done. Control endpoint stores key described in --aihelp and the manual; build clean, fast tests green
