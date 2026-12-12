---
id: BL-2797
title: Add the MASQUE options and SurlServerOptions members to the three hosts
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2690, BL-2689]
touches: [Application/Surl.Cli.UnitLibrary/CommandLineOptions.cs, Application/Surl.Api/SurlServerOptions.cs]
requirement: none
created: 2026-12-11
completed: 2026-12-12
---
# BL-2797 — Add the MASQUE options and SurlServerOptions members to the three hosts

## Goal

`--masque-address` and `--masque-client-address` exist on the command line and in the `-K` file, `SurlServerOptions` has `MasqueAddress` and `MasqueClientAddress`, `start_server` takes them through `arguments`, and the `masque` topic describes them.

## Context

Source: `Z:\repos\Surl\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`, item 6. ADR-0216 (BL-2684) is the design. Decision 3 gives the two options; BL-2689 built CONNECT-IP with the defaults in a record of the library, `10.78.0.1` and `10.78.0.2`. Follow ADR-0219's `--wireguard-address` rows for refusals (loopback, unspecified, multicast and link-local addresses, equal addresses, an option without a `masque://` listen URL: exit 2, `FailedInit`). `--proxy-allow-origin` is accepted with a `masque://` listen URL as well as a proxy or SOCKS one (BL-2690 may already have done it; say so in Notes).

## Acceptance criteria

- [x] Both options have an `OptionArgumentType`, are in the `masque` and `security` `--aihelp` categories, and every refusal of decision 3 is exit 2 (tests).
- [x] `SurlServerOptions` has the two members, added and never repurposed; a misused value is an `ArgumentException` (tests).
- [x] `start_server` `arguments` carries them (a test) and `StartServerSafetyCheck` needs no change (a test says so).
- [x] The `masque` topic's prose and example name them, and the `--aihelp` completeness tests pass.
- [x] `dotnet build -warnaserror` is clean, the fast tests pass, and the touched libraries stay at 100% line and branch coverage.

## Notes

- `--proxy-allow-origin` has no listen-URL refusal at all, so it was already accepted with a `masque://` listen URL (BL-2690; `StartServerToolTests` pins it).
- Both addresses are IPv4 only (ADR-0216 decision 7's table); loopback, unspecified, broadcast, multicast and link-local are refused as read, equal addresses (each as given or by default) and no `masque` listen URL are `(2)` refusals once the line is read (`MasqueOptionReader`). With `SURL_EXTENSIONS=0` the `masque` scheme is unclaimed, so the options are refused `(2)` as well.
- `SurlServerOptions.MasqueAddress` and `MasqueClientAddress` are `string?` (`MasqueArguments`); a non-IPv4 text is an `ArgumentException`, every other refusal is `surl`'s.
- `Surl.Composition` does not read the new `SurlCommandLine` members yet; BL-2883 builds `MasqueIpSettings` from them.
- Coverage measured: Surl.Cli.UnitLibrary 100/100, Surl.Api 100/100, Surl.Cli.Help.UnitLibrary 100/100, Surl.Mcp.UnitLibrary 100/100 (line/branch).

## Log

- 2026-12-11: Created.
- 2026-12-12: Backlog -> Doing.
- 2026-12-12: Doing -> Done. --masque-address and --masque-client-address on the command line, SurlServerOptions.MasqueAddress and MasqueClientAddress, start_server arguments and the masque topic
