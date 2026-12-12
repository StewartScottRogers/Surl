---
id: BL-2848
title: Integration tests for the VM socket listener: Linux vsock loopback, Windows Hyper-V loopback, real VM by hand (ADR-0218)
priority: Normal
assignee: Claude
pipeline: direct
depends-on: [BL-2847]
touches: [Foundation/Surl.Networking.UnitTests, Application/Surl.Api.UnitTests]
requirement: none
created: 2026-12-11
completed:
---
# BL-2848 — Integration tests for the VM socket listener: Linux vsock loopback, Windows Hyper-V loopback, real VM by hand (ADR-0218)

## Goal

The real transports are proven: Linux vsock:local over HTTP including 20 instances on *, Windows hyperv:loopback with a registered service, and a hand-run real VM checklist (ADR-0218 decision 10).

## Context

Decided by ADR-0218 (Documentation/Planning/Decisions/ADR-0218-surl-listens-on-a-hyper-v-socket-or-a-vsock.md); source: Surly bug report item 9. Model: BL-2836 to BL-2841 (ADR-0217) and the --unix-socket code (ADR-0094).

## Acceptance criteria

- [ ] Tests are in the Integration category with [OSCondition] and Assert.Inconclusive naming the missing module or registry key; the first run records whether the BCL Socket accepts the raw families on Linux and Windows and the numeric constants hold (any correction amends ADR-0218); the real VM steps are written in the task Notes.

## Notes

## Log

- 2026-12-11: Created.
- 2026-12-12: Backlog -> Doing.
