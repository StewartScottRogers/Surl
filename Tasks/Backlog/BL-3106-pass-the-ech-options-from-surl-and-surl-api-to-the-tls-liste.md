---
id: BL-3106
title: Pass the ECH options from surl and Surl.Api to the TLS listeners
priority: Low
assignee: Claude
pipeline: feature
depends-on: [BL-3104, BL-3105]
touches: [Application/Surl.Composition.UnitLibrary/ServerTlsComposition.cs, Application/Surl.Composition.UnitLibrary/SurlServerComposition.Start.cs, Application/Surl.Composition.UnitLibrary/CLAUDE.md, Application/Surl.Composition.UnitTests/EchCompositionTests.cs, Application/Surl.Api/SurlServerOptions.cs, Application/Surl.Api/SurlServerArguments.cs, Application/Surl.Api/README.md, Application/Surl.Api.UnitTests/SurlServerTests.Ech.cs]
requirement: none
created: 2026-12-30
completed:
---
# BL-3106 — Pass the ECH options from surl and Surl.Api to the TLS listeners

## Goal

`surl`, `Surl.Api` and so `surl-mcp` serve ECH when asked, and tell the caller the `ECHConfigList`.

## Context

Part of BL-3089. BL-3104 holds the keys in `ServerTlsSettings`, BL-3105 the options. Compose in
`ServerTlsComposition.cs`; write the line or file ADR-0240 decides from `SurlServerComposition.Start.cs`. `Surl.Api` gets
the matching members on `SurlServerOptions` and `SurlServerArguments`, and a way to read the `ECHConfigList` if ADR-0240
says so.

## Acceptance criteria

- [ ] `EchCompositionTests` shows composed TLS settings holding the key when asked, and none otherwise.
- [ ] A missing or malformed key file ends the start with the `SurlExitCode` ADR-0240 names.
- [ ] The start reports the `ECHConfigList` as ADR-0240 says.
- [ ] `SurlServerTests.Ech` starts a server on port 0 through `Surl.Api` and reads the configuration.
- [ ] `Surl.Api`'s `README.md` names the new members, `dotnet build -warnaserror` is clean and the fast tests pass.

## Notes

## Log

- 2026-12-30: Created.
