---
id: BL-3279
title: Serve dns on a local stream endpoint when --dns-transport keeps it off UDP
priority: Low
assignee: Claude
pipeline: direct
depends-on: []
touches: [Application/Surl.Cli.UnitLibrary/StreamEndpointCombination.cs, Application/Surl.Cli.UnitTests, Application/Surl.Cli.Help.UnitLibrary/AiHelpProse/AiHelpProse.ListenUrls.cs, Application/Surl.Cli.Help.UnitLibrary/ManualText/ManualText.ListenUrls.cs, Application/Surl.Cli.Help.UnitTests/ManualTextTests/ManualTextTests.ListenUrls.cs]
requirement: none
created: 2027-01-01
completed:
---
# BL-3279 — Serve dns on a local stream endpoint when --dns-transport keeps it off UDP

## Goal

`--unix-socket`, `--named-pipe` and `--vm-socket` serve a `dns` listen URL whose `--dns-transport` list keeps it off UDP.

## Context

ADR-0094 decision 2 refuses a `--dns-transport` list naming `udp` or `quic` and allows `tcp,tls,https`, but
`StreamEndpointCombination.DatagramSchemes` refuses `dns` whatever the list says. BL-3269 did the same rule for
`syslog` with `--syslog-transport` (ADR-0094 amendment 1).

## Acceptance criteria

- [ ] A test in `Surl.Cli.UnitTests` asserts that `--unix-socket` with `--dns-transport tcp` and a `dns` listen URL serves, and that a list naming `udp` or `quic`, the default included, exits 2.
- [ ] The `listen-urls` topic and the manual say when `dns` is refused.

## Notes

## Log

- 2027-01-01: Created.
