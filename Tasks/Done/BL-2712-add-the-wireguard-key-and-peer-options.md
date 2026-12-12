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
completed: 2026-12-11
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

- [x] `WireGuardOptionTests` covers each option's valid forms, a key that is not 32 bytes of base64, a duplicate peer, and each refusal, with exit codes and texts that never echo a secret.
- [x] Every path option is classified in `CommandLinePathMembers.cs`, and `CommandLinePathMembersTests` passes.
- [x] `AiHelpFactsTests` passes (each option has an argument type). Its `AiHelpTextTests` category page check passes, the category being ADR-0219's. If that category's topic only arrives with BL-2713, put the options in the `extended` category until then and say so in Notes.
- [x] `Application/Surl.Cli.UnitLibrary/CLAUDE.md` lists the options.
- [x] `dotnet build -warnaserror` is clean, the fast tests pass, and `Surl.Cli.UnitLibrary` stays at 100% line and branch coverage.

## Notes

- 2026-12-11 (BL-2712): `extended` is a `--aihelp` topic, not a help category, and `HelpTextTests.Answer_EveryOption_AppearsInAllAndInAtLeastOneCategory` requires every option category to be a `HelpCategories` row. So the options are in `testing` (the two loosenings in `security` and `testing`) until BL-2713 adds the `wireguard` category; BL-2713 should move all seven to `wireguard` (and decide whether the key and peer options also belong in `security`, as ADR-0219 decision 3 says; they do not widen anything, so they are not there now).
- Whole-line rules (a listen URL named `wireguard` must be given, 65th client, duplicates, unlisted preshared key, no client, tunnel address clash) are `WireGuardOptionReader.RefuseCombination`, hooked into `CommandLineParser.RefuseOptionGroupCombination` (one line; `CommandLineParser.cs` is outside `touches`, as is the one-line `HelpTextTests`/`AiHelpFactsTests` pinned-list upkeep). The `wireguard` scheme is not registered until BL-2713, so a command line carrying these options is refused (exit 2, "need a wireguard:// listen URL") until then; the valid forms are tested through the option table and `RefuseCombination` with a hand-built `ListenUrl`.
- Left to BL-2713: key file contents (32 bytes of base64, `CouldNotReadFile` for an unreadable one), the two loosenings' constant warnings, `SURL_EXTENSIONS=0` refusing the options as unknown, and end-to-end parse tests with a real `wireguard://` URL.
- Measured: `Surl.Cli.UnitLibrary` 100% line, 100% branch, worst CRAP 10; `Surl.Mcp.UnitLibrary` 100% line, 100% branch, worst CRAP 8.
- BL-2791 (IPv6 in the tunnel) landed: `WireGuardPeer` and `WireGuardTunnel` take IPv6 addresses, so the options accept IPv6 literals for `--wireguard-address` and `--wireguard-peer` and refuse nothing on family.

## Log

- 2026-12-11: Created.
- 2026-12-11: ADR-0219 decided: the option table is decision 3 (seven options, two loosenings that warn); two criteria added.
- 2026-12-11: Backlog -> Doing.
- 2026-12-11: Doing -> Done. surl parses the seven --wireguard-* options of ADR-0219 with refusals that never echo a key
