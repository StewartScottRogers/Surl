---
id: BL-2906
title: Expose the DPoP shaping options (--dpop-bind, --dpop-nonce and the rest) to Surl.Api
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2885]
touches: [Application/Surl.Api/SurlServerOptions.cs, Application/Surl.Api/SurlServerArguments.cs, Application/Surl.Api/CLAUDE.md, Application/Surl.Api.UnitTests/SurlServerArgumentsTests.cs]
requirement: none
created: 2026-12-12
completed: 2026-12-12
---
# BL-2906 — Expose the DPoP shaping options (--dpop-bind, --dpop-nonce and the rest) to Surl.Api

## Goal

A .NET test sets `DpopBind`, `DpopNonce`, `DpopNonceLifetimeSeconds`, `DpopIatWindowSeconds`, `DpopAlgorithms` and `DpopSeed` on `SurlServerOptions` and gets the server the same options give `surl`.

## Context

ADR-0223 decision 8 names the members; BL-2885 added the command-line options and BL-2742 only `DpopRequired`. Compose each as its option (a null or misused value is an `ArgumentException`), as BL-2742 did.

## Acceptance criteria

- [x] Each member exists with an XML doc comment and is composed as its option, with a test in `SurlServerArgumentsTests.cs`.
- [x] `Application/Surl.Api/CLAUDE.md` names the members, `dotnet build -warnaserror` is clean, the fast tests pass, and `Surl.Api` stays at 100% line and branch coverage.

## Notes

## Log

- 2026-12-12: Created.
- 2026-12-12: Backlog -> Doing.
- 2026-12-12: Doing -> Done. SurlServerOptions has DpopBind, DpopNonce, DpopNonceLifetimeSeconds, DpopIatWindowSeconds, DpopAlgorithms and DpopSeed, composed as the --dpop-* options
