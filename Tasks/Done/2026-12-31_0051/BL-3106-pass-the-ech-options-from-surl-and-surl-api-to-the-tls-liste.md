---
id: BL-3106
title: Pass the ECH options from surl and Surl.Api to the TLS listeners
priority: Low
assignee: Claude
pipeline: feature
depends-on: [BL-3104, BL-3105]
touches: [Application/Surl.Composition.UnitLibrary/ServerTlsComposition.cs, Application/Surl.Composition.UnitLibrary/SurlServerComposition.Start.cs, Application/Surl.Composition.UnitLibrary/CLAUDE.md, Application/Surl.Composition.UnitTests/EchCompositionTests.cs, Application/Surl.Api/SurlServerOptions.cs, Application/Surl.Api/SurlServerArguments.cs, Application/Surl.Api/README.md, Application/Surl.Api.UnitTests/SurlServerTests.Ech.cs, Application/Surl.Composition.UnitLibrary/EchKeyComposition.cs, Application/Surl.Composition.UnitLibrary/ComposedServing.cs, Application/Surl.Api/SurlServer.cs, Application/Surl.Api/CLAUDE.md, Application/Surl.Cli.UnitLibrary/CommandLineOptions.cs, Application/Surl.Cli.UnitLibrary/CLAUDE.md, Application/Surl.Cli.Help.UnitLibrary/AiHelpProse/AiHelpProse.Tls.cs, Application/Surl.Cli.Help.UnitLibrary/AiHelpProse/AiHelpProse.Testing.cs, Application/Surl.Cli.Help.UnitLibrary/ManualText/ManualText.EchOptions.cs, Application/Surl.Cli.Help.UnitTests/ManualTextTests/ManualTextTests.EchOptions.cs, Application/Surl.Cli.Help.UnitTests/HelpTextTests.cs, Application/Surl.Cli.Help.UnitTests/AiHelpTextTests.cs, Application/Surl.Composition.UnitTests/ServerTlsCompositionTests.cs]
requirement: none
created: 2026-12-30
completed: 2026-12-30
---
# BL-3106 — Pass the ECH options from surl and Surl.Api to the TLS listeners

## Goal

`surl`, `Surl.Api` and so `surl-mcp` serve ECH when asked, and tell the caller the `ECHConfigList`.

## Context

Part of BL-3089. BL-3104 holds the keys in `ServerTlsSettings`, BL-3105 the options. Compose in
`ServerTlsComposition.cs`; write the line or file ADR-0240 decides from `SurlServerComposition.Start.cs`. `Surl.Api` gets
the matching members on `SurlServerOptions` and `SurlServerArguments`, and a way to read the `ECHConfigList` if ADR-0240
says so.

BL-3105's help texts say no listener serves ECH yet and no throwaway key is made. Wiring changes them in the same diff:
`AiHelpProse.Tls.cs`, `AiHelpProse.Testing.cs`, `ManualText.EchOptions.cs` (and its pinned test) and the
`ThrowawayEchKeyExplanation` in `CommandLineOptions.cs` (and its pinned lines in `HelpTextTests`). Add those files to
`touches` when claiming. `Surl.Cli`'s `CLAUDE.md` says the same of the two members.

## Acceptance criteria

- [x] `EchCompositionTests` shows composed TLS settings holding the key when asked, and none otherwise.
- [x] A missing or malformed key file ends the start with the `SurlExitCode` ADR-0240 names.
- [x] The start reports the `ECHConfigList` as ADR-0240 says.
- [x] `SurlServerTests.Ech` starts a server on port 0 through `Surl.Api` and reads the configuration.
- [x] `Surl.Api`'s `README.md` names the new members, `dotnet build -warnaserror` is clean and the fast tests pass.

## Notes

- `EchKeyComposition` (new) reads the key files or makes the throwaway key only when a listen URL needs TLS. The start line is
  written by `ServerTlsComposition.WriteStartLines`, so `ComposedServing` carries `EchConfigListBase64` to `Surl.Api`.
- `surl-mcp` needs no change: the options reach it through `start_server` and the line is in its start log.
- Not wired here, filed before: QUIC listeners (BL-3136), the outcome on `TlsSession` (BL-3137), the certificate naming the
  public name (BL-3138).

## Log

- 2026-12-30: Created.
- 2026-12-30: Backlog -> Doing.
- 2026-12-30: Doing -> Done. surl, Surl.Api and surl-mcp serve ECH on TCP TLS listeners and report the ECHConfigList
