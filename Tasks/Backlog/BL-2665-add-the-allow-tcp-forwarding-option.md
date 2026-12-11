---
id: BL-2665
title: Add the --allow-tcp-forwarding option
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2664]
touches: [Application/Surl.Cli.UnitLibrary/CommandLineOptions.cs, Application/Surl.Cli.UnitLibrary/SurlCommandLine.cs, Application/Surl.Cli.UnitLibrary/CLAUDE.md, Application/Surl.Cli.UnitTests/AllowTcpForwardingOptionTests.cs, Application/Surl.Composition.UnitLibrary/ProtocolServerRegistrations.cs, Application/Surl.Composition.UnitLibrary/ComposedProtocolServices.cs, Application/Surl.Composition.UnitLibrary/SurlServerComposition.UnderTheLock.cs, Application/Surl.Composition.UnitLibrary/CLAUDE.md]
requirement: none
created: 2026-12-11
completed:
---
# BL-2665 — Add the --allow-tcp-forwarding option

## Goal

`surl --hostkey host_key --user alice:s3cret --allow-tcp-forwarding sftp://127.0.0.1:2222/` lets a logged-in client open `direct-tcpip` channels to loopback, or to the destinations listed, and warns at start that it does.

## Context

Source: `Z:\repos\Surly\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`, item 1. The ADR-0051 amendment (BL-2663) fixes the option's name, grammar, categories (`ssh`, `security`) and warning text. BL-2664 built the server side.

`--proxy-allow-origin` and its `ProxyAllowedOrigin` reader are the model for the destination grammar. The SSH server registration gets the allowed list and the composition's `IOriginConnector` with one line in `ProtocolServerRegistrations.cs`.

## Acceptance criteria

- [ ] `AllowTcpForwardingOptionTests` covers the bare option (loopback), a listed destination, several destinations, and each refusal with its exit code and text.
- [ ] The start warning is written exactly as the amendment words it, in the form the other loosening warnings use (`surl: warning: --allow-tcp-forwarding: ...`) (a test).
- [ ] The composed SSH server gets the allowed list and the origin connector, and `Application/Surl.Composition.UnitLibrary/CLAUDE.md` says so.
- [ ] `AiHelpFactsTests` and `AiHelpTextTests` pass, and `Application/Surl.Cli.UnitLibrary/CLAUDE.md` lists the option.
- [ ] `dotnet build -warnaserror` is clean, the fast tests pass, and both libraries stay at 100% line and branch coverage.

## Notes

## Log

- 2026-12-11: Created.
