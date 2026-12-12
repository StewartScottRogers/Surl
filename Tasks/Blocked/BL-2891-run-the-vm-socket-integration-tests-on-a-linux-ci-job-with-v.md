---
id: BL-2891
title: Run the VM socket integration tests on a Linux CI job with vsock_loopback loaded
priority: Normal
assignee: Claude
pipeline: feature
depends-on: []
touches: [.github/workflows/ci.yml]
requirement: none
created: 2026-12-12
completed:
---
# BL-2891 — Run the VM socket integration tests on a Linux CI job with vsock_loopback loaded

## Goal

A CI job on `ubuntu-latest` loads `vsock_loopback` and runs the Linux VM socket integration tests, so their first real run is recorded.

## Context

BL-2848 wrote two Linux-only tests in `Application/Surl.Api.UnitTests/SurlServerTests.VmSocketIntegration.cs` and BL-2867 two in `Foundation/Surl.Networking.UnitTests`, all `[TestCategory("Integration")]` with `[OSCondition(OperatingSystems.Linux)]`. They need `sudo modprobe vsock_loopback`. `ci.yml` runs only `TestCategory!=Integration` and the `Integration&UpstreamTestCases` job, so none of them ever runs, and BL-2848's criterion (record whether the BCL `Socket` accepts `AF_VSOCK` and the numeric constants hold) waits on this. ADR-0218 Amendment 2. Dispatch on `factory/phase-1` cancels an in-progress CI run (concurrency group): dispatch once.

## Acceptance criteria

- [ ] `ci.yml` has a Linux job that runs `sudo modprobe vsock_loopback`, then only the VM socket integration tests (a filter naming them, not every `Integration` test), and the job is skipped or marked when the module cannot load rather than passing silently.
- [ ] One dispatched run's log shows the four Linux VM socket tests passed (or each one's Inconclusive reason), and the run ID and outcome are recorded in BL-2848's Notes.
- [ ] Existing CI jobs are unchanged and still pass on Windows, Linux and macOS.

## Notes

## Log

- 2026-12-12: Created.
- 2026-12-12: Backlog -> Doing.
- 2026-12-12: Doing -> Blocked. Waiting for run:48982779961
