---
id: BL-3269
title: Refuse --unix-socket, --named-pipe and --vm-socket for every scheme that listens on UDP, and make the help say what is refused
priority: Normal
assignee: Claude
pipeline: feature
depends-on: []
touches: [Application/Surl.Cli.UnitLibrary/StreamEndpointCombination.cs, Application/Surl.Cli.UnitTests, Application/Surl.Cli.Help.UnitLibrary/AiHelpProse/AiHelpProse.ListenUrls.cs, Application/Surl.Cli.Help.UnitLibrary/ManualText/ManualText.ListenUrls.cs, Application/Surl.Cli.Help.UnitTests/ManualTextTests/ManualTextTests.ListenUrls.cs]
requirement: none
created: 2027-01-01
completed: 2027-01-01
---
# BL-3269 — Refuse --unix-socket, --named-pipe and --vm-socket for every scheme that listens on UDP, and make the help say what is refused

## Goal

Every scheme that listens on UDP is refused beside a local stream endpoint option, and `surl --aihelp listen-urls` and the manual name exactly what is refused.

## Context

Found while doing BL-3255, by reading the code only. `StreamEndpointCombination.DatagramSchemes` holds `tftp`, `coap`, `coaps` and `dns`, but `webtransport` and `wireguard` also listen on UDP only, and `syslog` and `masque` listen on UDP and TCP; decide for each of those two whether it is refused (as `dns` is). ADR-0094 decision 2, ADR-0217, ADR-0218. Separately, the manual's LISTEN URLS section says `ftp or ftps are refused` with `--unix-socket`, while the code does not refuse them and the `listen-urls` topic says they are served.

## Acceptance criteria

- [x] A test in `Surl.Cli.UnitTests` asserts exit 2 for `--unix-socket`, `--named-pipe` and `--vm-socket` with each of `webtransport` and `wireguard`, and pins the chosen answer for `syslog` and `masque`.
- [x] The `listen-urls` topic and the manual name the refused schemes as the code has them, and the manual no longer says `ftp` or `ftps` are refused.

## Notes

Decided (ADR-0094 amendment 1): `masque` is refused; `syslog` is refused while `--syslog-transport` names `udp` (the default) and served with
`--syslog-transport tcp`; `syslogs` is served. `dns` with a TCP-only `--dns-transport` is still refused: filed as BL-3279.

## Log

- 2027-01-01: Created.
- 2027-01-01: Backlog -> Doing.
- 2027-01-01: Doing -> Done. Stream endpoint options refuse every scheme that listens on UDP, and the help and manual name them
