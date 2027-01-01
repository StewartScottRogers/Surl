---
id: BL-3231
title: Stop the WireGuard tunnel tests timing out on a loaded machine
priority: Normal
assignee: Claude
pipeline: direct
depends-on: []
touches: [Protocols/Proxy/Surl.Extended.Protocol.WireGuard.UnitTests]
requirement: none
created: 2027-01-01
completed:
---
# BL-3231 — Stop the WireGuard tunnel tests timing out on a loaded machine

## Goal

`Surl.Extended.Protocol.WireGuard.UnitTests` passes repeatedly on a loaded Windows machine.

## Context

On 2027-01-01, on a 32 GB Windows machine at about 80% CPU, the project passed 136 of 136 on one run and failed 10 to 13 tests at 10 s each on others, run alone. One failing test passes when run by itself. Find what the tests wait on; do not just raise the timeout without knowing why it is hit.

## Acceptance criteria

- [ ] The Notes name the cause of the 10 s timeouts.
- [ ] The project passes 10 runs in a row while the machine is loaded.

## Notes

## Log

- 2027-01-01: Created.
- 2027-01-01: Backlog -> Doing.
