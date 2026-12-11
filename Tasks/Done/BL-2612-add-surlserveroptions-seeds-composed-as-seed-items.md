---
id: BL-2612
title: Add SurlServerOptions.Seeds, composed as --seed items
priority: High
assignee: Claude
pipeline: feature
depends-on: [BL-2609]
touches: [Application/Surl.Api/SurlServerOptions.cs, Application/Surl.Api/SurlServerArguments.cs, Application/Surl.Api/CLAUDE.md, Application/Surl.Api.UnitTests/SurlServerArgumentsTests.cs, Application/Surl.Api.UnitTests/SurlServerTests.Seeds.cs]
requirement: none
created: 2026-12-11
completed: 2026-12-11
---
# BL-2612 — Add SurlServerOptions.Seeds, composed as --seed items

## Goal

A .NET test can give `SurlServerOptions.Seeds` items such as `routes:add_route;method=POST;path=/graphql;status=200;content_type=application/json;body={...}`, and the instance starts with them seeded.

## Context

Source: `Z:\repos\Surly\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`, item 2. The C# twins of the GraphQL, JSON-RPC, Connect and OTLP recipes need a typed member. The ADR-0201 amendment (BL-2609) decides it.

`Application/Surl.Api/CLAUDE.md` describes how items such as `Cookies`, `Groups` and `Faults` are composed: `SurlServerArguments.Compose` writes each one as its option. Seeds work the same way. The member is generic, so it serves every store's seed operations, `routes` included.

Stand-in: the seeds are applied at start. `--seed` seeds keep the behaviour `surl` already gives them on reset (check `ConfiguredSeed` and ADR-0200), and the CLAUDE.md entry says what that behaviour is.

Oracle: upstream curl. The HTTP answer a route gives is pinned in BL-2615. Here the member only composes `surl`'s own words.

## Acceptance criteria

- [x] `SurlServerOptions.Seeds` (`IList<string>`) exists with an XML doc comment. Each item is composed as one `--seed` word pair after `--set-cookie` and before `--log-level` (ADR-0201 amendment 2026-12-11, decision 6) (a test in `SurlServerArgumentsTests.cs`).
- [x] A null item is an `ArgumentException`. A malformed item is `surl`'s own refusal, thrown as `SurlServerStartException` with `surl`'s text (tests).
- [x] A test in `SurlServerTests.Seeds.cs` starts an `http` instance through the fake listener with a `routes:add_route` seed for `POST /graphql`. A POST is answered 200 with the JSON body.
- [x] The `Application/Surl.Api/CLAUDE.md` list of composed members includes `Seeds`.
- [x] `dotnet build -warnaserror` is clean, the fast tests pass, and `Surl.Api` stays at 100% line and branch coverage.

## Notes

## Log

- 2026-12-11: Created.
- 2026-12-11: BL-2609 decided the place: after `--set-cookie`, before `--log-level`; `AdditionalArguments` seeds apply after these. Seeds are gone after reset unless `keep_on_reset`.
- 2026-12-11: Backlog -> Doing.
- 2026-12-11: Doing -> Done. SurlServerOptions.Seeds composes --seed items after --set-cookie; Surl.Api at 100%
