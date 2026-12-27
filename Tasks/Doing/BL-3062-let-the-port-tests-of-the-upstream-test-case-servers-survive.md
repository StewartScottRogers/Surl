---
id: BL-3062
title: Let the port tests of the upstream test-case servers survive a port another program holds
priority: Normal
assignee: Claude
pipeline: direct
depends-on: []
touches: [Conformance/Surl.Conformance.UpstreamTestCases.UnitTests]
requirement: NFR-002
created: 2026-12-27
completed:
---
# BL-3062 — Let the port tests of the upstream test-case servers survive a port another program holds

## Goal

No test of `Surl.Conformance.UpstreamTestCases.UnitTests` fails because another program holds a port the test drew.

## Context

- Trial release run 52168737728 (pull request 276), job `Fast tests linux-arm64 (all)`: `UpstreamTestCaseServerHalvesPortTests.StartAsync_AListenerCannotBind_TheErrorNamesItsSchemeTransportAndAddress` expected the Unix socket listener to be the one that cannot bind, but "The http listener over TCP on 127.0.0.1:23735 could not bind: AddressInUse" came first. The registry gives ports of its own range; it cannot know that another process holds one.
- BL-3008 let two sibling tests accept a second draw of numbers. This one, and perhaps others, does not. The registry's tests may run beside each other and beside other test projects.

## Acceptance criteria

- [ ] The test proves that the error names the scheme, the transport and the address of the Unix socket listener, also when a drawn TCP port is held by another program. A test that holds a drawn port on purpose shows it.
- [ ] Every other test in the project that binds a drawn port was checked for the same fault; the Notes name each and what was found.
- [ ] Only "address in use" on a drawn port leads to another draw, a bounded number of times; any other failure fails the test at once.

## Notes

## Log

- 2026-12-27: Created.
- 2026-12-27: Backlog -> Doing.
