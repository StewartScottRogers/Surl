---
id: BL-2714
title: Expose the WireGuard peer to the in-process hosts
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2713]
touches: [Application/Surl.Api/SurlServerOptions.cs, Application/Surl.Api/SurlServerArguments.cs, Application/Surl.Api/CLAUDE.md, Application/Surl.Api.UnitTests/SurlServerArgumentsTests.cs, Application/Surl.Api.UnitTests/SurlServerTests.WireGuard.cs, Application/Surl.Mcp.UnitTests/StartServerToolTests.cs]
requirement: none
created: 2026-12-11
completed: 2026-12-12
---
# BL-2714 — Expose the WireGuard peer to the in-process hosts

## Goal

A .NET test runs the peer in process through `SurlServerOptions`: a listen URL plus the key members ADR-0219 names. An agent starts it with a `start_server` listen URL and the key options in `arguments`.

## Context

Source: `Z:\repos\Surly\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`, item 10. The C# twin wants "the peer as a `SurlServerOptions` listener"; the agent twin wants "the peer as a `start_server` listen URL". BL-2713 registered the server.

A key held in memory is passed through `ApiTestSeams.StartFiles`, as other key files are. A test that needs an extended server sets `AreExtensionsTurnedOn = true`.

## Acceptance criteria

- [x] The members exist with XML doc comments, each composed as its option, and a private key is never written to `Log` (tests in `SurlServerArgumentsTests.cs`).
- [x] A test in `SurlServerTests.WireGuard.cs` handshakes with a test initiator through the fake listener and fetches a file over HTTP inside the tunnel.
- [x] A test in `StartServerToolTests.cs` starts the peer through `start_server`, and the start log shows the public key line ADR-0219 decides.
- [x] `Application/Surl.Api/CLAUDE.md` names the members.
- [x] `dotnet build -warnaserror` is clean, the fast tests pass, and `Surl.Api` stays at 100% line and branch coverage.

## Notes

## Log

- 2026-12-11: Created.
- 2026-12-11: ADR-0219 decided: member names are decision 7's; one criterion added.
- 2026-12-12: Backlog -> Doing.
- 2026-12-12: Doing -> Done. The WireGuard peer is a SurlServerOptions listener (WireGuardPrivateKey, WireGuardPeers, WireGuardAddress, WireGuardMtu, WireGuardAcceptAnyPeer, WireGuardSeed) and SurlServer.WireGuardPublicKey; start_server takes it in arguments
