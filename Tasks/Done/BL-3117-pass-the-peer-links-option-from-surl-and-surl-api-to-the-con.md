---
id: BL-3117
title: Pass the peer links option from surl and Surl.Api to the content store
priority: Low
assignee: Claude
pipeline: feature
depends-on: [BL-3112, BL-3116]
touches: [Application/Surl.Composition.UnitLibrary/SurlServerComposition.cs, Application/Surl.Composition.UnitLibrary/SurlServerComposition.Start.cs, Application/Surl.Composition.UnitLibrary/CLAUDE.md, Application/Surl.Composition.UnitTests/PeerLinksCompositionTests.cs, Application/Surl.Api/SurlServerOptions.cs, Application/Surl.Api/SurlServerArguments.cs, Application/Surl.Api/README.md, Application/Surl.Api.UnitTests/SurlServerTests.PeerLinks.cs, Application/Surl.Cli.Help.UnitLibrary/AiHelpProse/AiHelpProse.Security.cs, Application/Surl.Cli.Help.UnitLibrary/AiHelpProse/AiHelpProse.Ssh.cs, Application/Surl.Cli.Help.UnitLibrary/ManualText/ManualText.LooseningOptions.cs, Application/Surl.Cli.Help.UnitTests/ManualTextTests/ManualTextTests.LooseningOptions.cs, Application/Surl.Cli.UnitLibrary/CLAUDE.md]
requirement: none
created: 2026-12-30
completed: 2026-12-30
---
# BL-3117 — Pass the peer links option from surl and Surl.Api to the content store

## Goal

`surl`, `Surl.Api` and so `surl-mcp` let a peer make content-store links only when asked, with a warning.

## Context

Part of BL-3090. BL-3112 is the store switch, BL-3116 the option. Map it in `SurlServerComposition.cs`'s
`MapExposureOptions` and write the warning from the start. `Surl.Api` gets the property on `SurlServerOptions` and its
line in `SurlServerArguments`.

## Acceptance criteria

- [x] `PeerLinksCompositionTests` shows the content store's switch on with the option and off without it.
- [x] The start writes ADR-0242's warning only when the option is on.
- [x] `SurlServerTests.PeerLinks` starts a server through the new property.
- [x] `Surl.Api`'s `README.md` names the property.
- [x] `dotnet build -warnaserror` is clean and the fast tests pass.

## Notes

- BL-3112: a link's time of making comes from `ContentStore.LinkClock` (an `init` property, `TimeProvider.System` by default); set it to the instance's `TimeProvider` in `ComposeContentStore`.
- BL-3116: the help says `--allow-peer-links` is read and not yet acted on. Once it is wired, rewrite that in `AiHelpProse.Security.cs`, `AiHelpProse.Ssh.cs`, `ManualText.LooseningOptions.cs` (with `ManualTextTests.LooseningOptions.cs`) and `Surl.Cli.UnitLibrary`'s `CLAUDE.md`.
- Done: the store switch and `LinkClock` in `ComposeContentStore`, the warning in `WritePeerLinksWarning` (listeners and `mcp+stdio:`), `SurlServerOptions.AllowPeerLinks`. No protocol server makes a link yet, and every text says so. Also edited, beyond `touches`: `ComposedServing.cs`, `McpStdioComposition.cs`, `AiHelpTextTests.cs` (the quoted warning's row).
- Coverage: 0 failing members in Surl.Composition.UnitLibrary, Surl.Api and Surl.Cli.Help.UnitLibrary.

## Log

- 2026-12-30: Created.
- 2026-12-30: Backlog -> Doing.
- 2026-12-30: Doing -> Done. surl, Surl.Api and mcp+stdio pass --allow-peer-links to the content store and warn; no protocol makes a link yet
