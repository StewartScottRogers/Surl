---
id: BL-2847
title: Serve a VM socket through Surl.Composition, Surl.Api and start_server: SurlServerOptions.VmSocket and BoundVmSocket (ADR-0218)
priority: Normal
assignee: Claude
pipeline: direct
depends-on: [BL-2845, BL-2846]
touches: [Application/Surl.Api/SurlServerOptions.cs, Application/Surl.Api/SurlServer.cs, Application/Surl.Composition.UnitLibrary/SurlServerComposition.BindFailures.cs, Foundation/Surl.Output.UnitLibrary/ListenerStatusLine.cs, Application/Surl.Mcp.UnitLibrary/StartServerSafetyCheck.cs, Application/Surl.Mcp.UnitLibrary/StartServerTool.cs]
requirement: none
created: 2026-12-11
completed: 2026-12-12
---
# BL-2847 — Serve a VM socket through Surl.Composition, Surl.Api and start_server: SurlServerOptions.VmSocket and BoundVmSocket (ADR-0218)

## Goal

SurlServerOptions.VmSocket, SurlServer.BoundVmSocket, the status line over hyperv:// or vsock://, and start_server's vm_socket and reach (loopback only for hyperv:loopback and vsock:local) work as ADR-0218 decisions 7, 8 and 11 say.

## Context

Decided by ADR-0218 (Documentation/Planning/Decisions/ADR-0218-surl-listens-on-a-hyper-v-socket-or-a-vsock.md); source: Surly bug report item 9. Model: BL-2836 to BL-2841 (ADR-0217) and the --unix-socket code (ADR-0094).

## Acceptance criteria

- [x] Status line, BoundVmSocket with a * port resolved, refusal together with UnixSocket or NamedPipe, and StartServerSafetyCheck's treatment of every endpoint kind are fast tests; surl never touches the registry (a test over the source tree names no Registry type); coverage and complexity gates hold.

## Notes

- BL-2846 parses --vm-socket only. The any-form loosening warning (ADR-0218 decision 6), the 45 refusals and binding belong here; the --aihelp listen-urls prose says they are not wired until this lands.

## Log

- 2026-12-11: Created.
- 2026-12-12: Backlog -> Doing.
- 2026-12-12: Implemented. Measure-CodeQuality (Networking, Output, Composition, Api, Mcp.UnitLibrary, Cli.Help): 100% line, 100% branch, 0 failing members, worst CRAP 10.
- 2026-12-12: Doing -> Done. surl, Surl.Api and start_server serve a VM socket (SurlServerOptions.VmSocket, BoundVmSocket, status line, any warning, local-only reach); 100% coverage measured
