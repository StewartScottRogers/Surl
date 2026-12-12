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
completed:
---
# BL-2797 — Add the MASQUE options and SurlServerOptions members to the three hosts

## Goal

`--masque-address` and `--masque-client-address` exist on the command line and in the `-K` file, `SurlServerOptions` has `MasqueAddress` and `MasqueClientAddress`, `start_server` takes them through `arguments`, and the `masque` topic describes them.

## Context

Source: `Z:\repos\Surl\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`, item 6. ADR-0216 (BL-2684) is the design. Decision 3 gives the two options; BL-2689 built CONNECT-IP with the defaults in a record of the library, `10.78.0.1` and `10.78.0.2`. Follow ADR-0219's `--wireguard-address` rows for refusals (loopback, unspecified, multicast and link-local addresses, equal addresses, an option without a `masque://` listen URL: exit 2, `FailedInit`). `--proxy-allow-origin` is accepted with a `masque://` listen URL as well as a proxy or SOCKS one (BL-2690 may already have done it; say so in Notes).

## Acceptance criteria

- [ ] Both options have an `OptionArgumentType`, are in the `masque` and `security` `--aihelp` categories, and every refusal of decision 3 is exit 2 (tests).
- [ ] `SurlServerOptions` has the two members, added and never repurposed; a misused value is an `ArgumentException` (tests).
- [ ] `start_server` `arguments` carries them (a test) and `StartServerSafetyCheck` needs no change (a test says so).
- [ ] The `masque` topic's prose and example name them, and the `--aihelp` completeness tests pass.
- [ ] `dotnet build -warnaserror` is clean, the fast tests pass, and the touched libraries stay at 100% line and branch coverage.

## Notes

## Log

- 2026-12-11: Created.
- 2026-12-12: Backlog -> Doing.
