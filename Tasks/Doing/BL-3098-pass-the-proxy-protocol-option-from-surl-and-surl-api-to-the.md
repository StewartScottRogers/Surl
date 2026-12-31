---
id: BL-3098
title: Pass the PROXY protocol option from surl and Surl.Api to the serving engine, with its warning
priority: Low
assignee: Claude
pipeline: feature
depends-on: [BL-3121, BL-3122, BL-3191]
touches: [Application/Surl.Composition.UnitLibrary/ComposedServing.cs, Application/Surl.Composition.UnitLibrary/ProxyProtocolComposition.cs, Application/Surl.Composition.UnitLibrary/SurlServerComposition.Start.cs, Application/Surl.Composition.UnitLibrary/CLAUDE.md, Application/Surl.Composition.UnitTests/ProxyProtocolCompositionTests.cs, Application/Surl.Api/SurlServerOptions.cs, Application/Surl.Api/SurlServerArguments.cs, Application/Surl.Api/README.md, Application/Surl.Api.UnitTests/SurlServerTests.ProxyProtocol.cs]
requirement: none
created: 2026-12-30
completed:
---
# BL-3098 — Pass the PROXY protocol option from surl and Surl.Api to the serving engine, with its warning

## Goal

`surl`, `Surl.Api` and so `surl-mcp` read PROXY protocol headers when asked, with a start-up warning.

## Context

Part of BL-3088. BL-3121 is the engine setting, BL-3122 the option. The engine is built in `ComposedServing.cs`; put the
composition and the warning in `ProxyProtocolComposition.cs`, as `TcpForwardingComposition` does. `Surl.Api` gets a
property on `SurlServerOptions` and its line in `SurlServerArguments`. The control listener's own engine never reads
the header.

## Acceptance criteria

- [ ] `ProxyProtocolCompositionTests` shows a composed server reading a header over `InMemoryConnection` with the option, and not without it.
- [ ] The start writes the warning ADR-0239 words when the option is on, and nothing when it is off.
- [ ] `SurlServerTests.ProxyProtocol` starts a server through the new property and sees the claimed address among its events.
- [ ] `Surl.Api`'s `README.md` names the property.
- [ ] `dotnet build -warnaserror` is clean and the fast tests pass.

## Notes

## Log

- 2026-12-30: Created.
- 2026-12-30: Backlog -> Doing.
