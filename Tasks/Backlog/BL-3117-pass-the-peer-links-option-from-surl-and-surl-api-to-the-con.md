---
id: BL-3117
title: Pass the peer links option from surl and Surl.Api to the content store
priority: Low
assignee: Claude
pipeline: feature
depends-on: [BL-3112, BL-3116]
touches: [Application/Surl.Composition.UnitLibrary/SurlServerComposition.cs, Application/Surl.Composition.UnitLibrary/SurlServerComposition.Start.cs, Application/Surl.Composition.UnitLibrary/CLAUDE.md, Application/Surl.Composition.UnitTests/PeerLinksCompositionTests.cs, Application/Surl.Api/SurlServerOptions.cs, Application/Surl.Api/SurlServerArguments.cs, Application/Surl.Api/README.md, Application/Surl.Api.UnitTests/SurlServerTests.PeerLinks.cs]
requirement: none
created: 2026-12-30
completed:
---
# BL-3117 — Pass the peer links option from surl and Surl.Api to the content store

## Goal

`surl`, `Surl.Api` and so `surl-mcp` let a peer make content-store links only when asked, with a warning.

## Context

Part of BL-3090. BL-3112 is the store switch, BL-3116 the option. Map it in `SurlServerComposition.cs`'s
`MapExposureOptions` and write the warning from the start. `Surl.Api` gets the property on `SurlServerOptions` and its
line in `SurlServerArguments`.

## Acceptance criteria

- [ ] `PeerLinksCompositionTests` shows the content store's switch on with the option and off without it.
- [ ] The start writes ADR-0242's warning only when the option is on.
- [ ] `SurlServerTests.PeerLinks` starts a server through the new property.
- [ ] `Surl.Api`'s `README.md` names the property.
- [ ] `dotnet build -warnaserror` is clean and the fast tests pass.

## Notes

- BL-3112: a link's time of making comes from `ContentStore.LinkClock` (an `init` property, `TimeProvider.System` by default); set it to the instance's `TimeProvider` in `ComposeContentStore`.

## Log

- 2026-12-30: Created.
