---
id: BL-2878
title: Add the ClientHintRuleAppliedEvent to the event stream
priority: Low
assignee: Claude
pipeline: feature
depends-on: [BL-2772]
touches: [Foundation/Surl.Protocol.Abstractions.UnitLibrary/ClientHintRuleAppliedEvent.cs, Foundation/Surl.Protocol.Abstractions.UnitTests/ClientHintRuleAppliedEventTests.cs, Application/Surl.Api/SurlEventKind.cs, Application/Surl.Api/SurlEventFacts.cs, Application/Surl.Api.UnitTests/SurlEventFactsTests.cs]
requirement: none
created: 2026-12-12
completed: 2026-12-12
---
# BL-2878 — Add the ClientHintRuleAppliedEvent to the event stream

## Goal

A `ClientHintRuleAppliedEvent` record exists and every host can query and filter it, so BL-2773 can publish which `--vary` rule chose a file (ADR-0226 decision 10).

## Context

ADR-0226 decision 10 and ADR-0171 ("Event kinds" extension point): a new `SurlEvent` record overrides `ExchangeId`, `Scheme` and `WriteMembers`; `Surl.Api` gains one `SurlEventKind` member; the control endpoint and `surl-mcp` need no edit, and each host's guard test fails until that is true. Model: `CookieReceivedEvent` (`Surl.Protocol.Abstractions`), including the 256-byte bound on `Value`.

Members: `ExchangeId`, `Scheme`, `Path` (request path), `RuleNumber` (1-based among the `--vary` items as given, `0` when none matched), `Field`, `Value` (the request's value of the rule's field, cut to 256 bytes; empty when `RuleNumber` is 0 or the field was absent) and `File` (the content-store path chosen; empty when `RuleNumber` is 0).

## Acceptance criteria

- [x] `ClientHintRuleAppliedEvent` is in `Surl.Protocol.Abstractions`, with XML doc comments and `WriteMembers` for every member; a test pins the written members and the 256-byte cut (never in the middle of a surrogate pair).
- [x] `SurlEventKind` has the member, `SurlEventFacts` maps it, and the guard tests in `Surl.Api.UnitTests`, `Surl.Control.UnitTests` and `Surl.Mcp.UnitTests` pass with no edit to the control endpoint or `surl-mcp`.
- [x] `dotnet build -warnaserror` is clean, the fast tests pass, and the touched libraries stay at 100% line and branch coverage.

## Notes

## Log

- 2026-12-12: Created.
- 2026-12-12: Backlog -> Doing.
- 2026-12-12: Doing -> Done. ClientHintRuleAppliedEvent added; SurlEventKind, control JSON and MCP kind lists mapped; Abstractions, Control, Api, Mcp libraries at 100% line and branch
