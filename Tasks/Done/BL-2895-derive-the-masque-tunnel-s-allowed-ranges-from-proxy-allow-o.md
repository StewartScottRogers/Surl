---
id: BL-2895
title: Derive the MASQUE tunnel's allowed ranges from --proxy-allow-origin instead of the loopback default
priority: Normal
assignee: Claude
pipeline: feature
depends-on: []
touches: [Application/Surl.Composition.UnitLibrary/MasqueTunnelComposition.cs]
requirement: none
created: 2026-12-12
completed: 2026-12-12
---
# BL-2895 — Derive the MASQUE tunnel's allowed ranges from --proxy-allow-origin instead of the loopback default

## Goal

A `masque://` instance started with `--proxy-allow-origin` lets CONNECT-IP and CONNECT-UDP reach exactly the ranges that option names, and the loopback-only default stays when it is absent.

## Context

BL-2883 (2026-12-12) wired `MasqueTunnelListeners` into `Surl.Composition` (`MasqueTunnelComposition`), but the tunnel's allowed ranges are still `MasqueIpSettings.Default` (loopback), as the Composition `CLAUDE.md` notes. BL-2690 accepts `--proxy-allow-origin` with `masque://` and BL-2797 noted no listen-URL check exists for it. Read ADR-0216 (all amendments) for how allowed ranges and the security warning work, and follow how the HTTP proxy derives its allowed origins from the same option. Secure by default: widening beyond loopback happens only when asked, and is warned.

## Acceptance criteria

- [x] With `--proxy-allow-origin <range>` the tunnel admits a target in that range and refuses one outside it with the ADR's refusal (composition tests); without the option only loopback is admitted, as today.
- [x] The widening is warned at startup as ADR-0216 says, and `--aihelp masque` describes it truthfully (every example still runs as shown).
- [x] `dotnet build -warnaserror` is clean, the fast tests pass, and the touched libraries stay at 100% line and branch coverage.

## Notes

## Log

- 2026-12-12: Created.
- 2026-12-12: Backlog -> Doing.
- 2026-12-12: Doing -> Done. MASQUE CONNECT-IP and CONNECT-UDP follow --proxy-allow-origin (loopback only without it); startup warning names the widened ranges
