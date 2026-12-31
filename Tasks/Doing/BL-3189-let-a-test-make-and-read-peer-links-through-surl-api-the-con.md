---
id: BL-3189
title: Let a test make and read peer links through Surl.Api, the control endpoint and surl-mcp
priority: Low
assignee: Claude
pipeline: feature
depends-on: [BL-3112, BL-3117]
touches: [Application/Surl.Api, Application/Surl.Api.UnitTests, Application/Surl.Composition.Stores.UnitLibrary, Application/Surl.Composition.Stores.UnitTests, Application/Surl.Control, Application/Surl.Control.UnitTests, Application/Surl.Mcp.UnitLibrary, Application/Surl.Mcp.UnitTests]
requirement: none
created: 2026-12-30
completed:
---
# BL-3189 — Let a test make and read peer links through Surl.Api, the control endpoint and surl-mcp

## Goal

A test can make and read a peer link through `Surl.Api`, the loopback control endpoint and `surl-mcp`.

## Context

Part of BL-3090; ADR-0242 decision 9: `ContentStore.CreateLinkForTheTest` and `ReadLinkForTheTest` (BL-3112) passed through, as ADR-0241 decision 6 does for owners. BL-3117 adds `AllowPeerLinks`.

## Acceptance criteria

- [ ] A test through each of the three hosts makes a link and reads its target.
- [ ] With peer links off, or a target ADR-0242 refuses, each answers a refusal and makes nothing.
- [ ] Making one publishes `StoreChange.LinkCreated` with no exchange.
- [ ] `Surl.Api`'s `README.md` names the members, `dotnet build -warnaserror` is clean and the fast tests pass.

## Notes

## Log

- 2026-12-30: Created.
- 2026-12-31: Backlog -> Doing.
