---
id: BL-2712
title: Add the WireGuard key and peer options
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2711]
touches: [Application/Surl.Cli.UnitLibrary/CommandLineOptions.cs, Application/Surl.Cli.UnitLibrary/SurlCommandLine.cs, Application/Surl.Cli.UnitLibrary/CLAUDE.md, Application/Surl.Cli.UnitTests/WireGuardOptionTests.cs, Application/Surl.Mcp.UnitLibrary/CommandLinePathMembers.cs]
requirement: none
created: 2026-12-11
completed:
---
# BL-2712 — Add the WireGuard key and peer options

## Goal

`surl` parses the options ADR-0219 names for:
- the peer's private key (a file, or a generated key whose public half is printed);
- each allowed client's public key, preshared key and tunnel address;
- the inner address map.

## Context

Source: `Z:\repos\Surly\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`, item 10. ADR-0219 (BL-2703) fixes the names, grammar, categories and refusals.

Keys are base64 as WireGuard's own tools write them (32 bytes). A private or preshared key is a secret: mark the row `ArgumentHoldsSecret`. Key files are read at start through `ReadStartFile`, and every path option is classified in `CommandLinePathMembers.cs`.

The registration that consumes the options is BL-2713. Until it lands, the options parse but nothing serves them.

## Acceptance criteria

- [ ] `WireGuardOptionTests` covers each option's valid forms, a key that is not 32 bytes of base64, a duplicate peer, and each refusal, with exit codes and texts that never echo a secret.
- [ ] Every path option is classified in `CommandLinePathMembers.cs`, and `CommandLinePathMembersTests` passes.
- [ ] `AiHelpFactsTests` passes (each option has an argument type). Its `AiHelpTextTests` category page check passes, the category being ADR-0219's. If that category's topic only arrives with BL-2713, put the options in the `extended` category until then and say so in Notes.
- [ ] `Application/Surl.Cli.UnitLibrary/CLAUDE.md` lists the options.
- [ ] `dotnet build -warnaserror` is clean, the fast tests pass, and `Surl.Cli.UnitLibrary` stays at 100% line and branch coverage.

## Notes

- BL-2791 (IPv6 in the tunnel) landed: `WireGuardPeer` and `WireGuardTunnel` take IPv6 addresses, so the options accept IPv6 literals for `--wireguard-address` and `--wireguard-peer` and refuse nothing on family.

## Log

- 2026-12-11: Created.
- 2026-12-11: ADR-0219 decided: the option table is decision 3 (seven options, two loosenings that warn); two criteria added.
- 2026-12-11: Backlog -> Doing.
