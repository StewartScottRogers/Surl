---
id: BL-2665
title: Add the --allow-tcp-forwarding and --tcp-forwarding-destination options
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2664]
touches: [Application/Surl.Cli.UnitLibrary/CommandLineOptions.cs, Application/Surl.Cli.UnitLibrary/SurlCommandLine.cs, Application/Surl.Cli.UnitLibrary/CLAUDE.md, Application/Surl.Cli.UnitTests/AllowTcpForwardingOptionTests.cs, Application/Surl.Composition.UnitLibrary/ProtocolServerRegistrations.cs, Application/Surl.Composition.UnitLibrary/ComposedProtocolServices.cs, Application/Surl.Composition.UnitLibrary/SurlServerComposition.UnderTheLock.cs, Application/Surl.Composition.UnitLibrary/CLAUDE.md]
requirement: none
created: 2026-12-11
completed: 2026-12-11
---
# BL-2665 — Add the --allow-tcp-forwarding and --tcp-forwarding-destination options

## Goal

`surl --hostkey host_key --user alice:s3cret --allow-tcp-forwarding sftp://127.0.0.1:2222/` lets a logged-in client open `direct-tcpip` channels to loopback, or to the destinations listed, and warns at start that it does.

## Context

Source: `Z:\repos\Surly\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`, item 1. The ADR-0051 amendment (BL-2663) fixes the option's name, grammar, categories (`ssh`, `security`) and warning text. BL-2664 built the server side.

`--proxy-allow-origin` and its `ProxyAllowedOrigin` reader are the model for the destination grammar. The SSH server registration gets the allowed list and the composition's `IOriginConnector` with one line in `ProtocolServerRegistrations.cs`.

## Acceptance criteria

- [x] `AllowTcpForwardingOptionTests` covers the bare switch (loopback), `--tcp-forwarding-destination` once and repeated, the destination grammar, a destination without the switch (exit 2), a malformed destination (exit 2), and each refusal with its exit code and text.
- [x] The start warnings (one for the switch, one per destination) are written exactly as ADR-0051 Amendment 3 decision 5 words them (a test).
- [x] The composed SSH server gets an `AllowedOriginRule` of loopback widened by the listed ranges (or every address for `*`) in its origin connector (a test).
- [x] The composed SSH server gets the allowed list and the origin connector, and `Application/Surl.Composition.UnitLibrary/CLAUDE.md` says so.
- [x] `AiHelpFactsTests` and `AiHelpTextTests` pass, and `Application/Surl.Cli.UnitLibrary/CLAUDE.md` lists the option.
- [x] `dotnet build -warnaserror` is clean, the fast tests pass, and both libraries stay at 100% line and branch coverage.

## Notes

## Log

- 2026-12-11: Created.
- 2026-12-11: ADR-0051 Amendment 3 decided two options: switch --allow-tcp-forwarding (loopback) plus repeatable --tcp-forwarding-destination <host[:ports]|range[:ports]|*>; criteria and title adjusted.
- 2026-12-11: Backlog -> Doing.
- 2026-12-11: Doing -> Done. Added --allow-tcp-forwarding and --tcp-forwarding-destination, composed into the SSH server; Cli and Composition at 100%
