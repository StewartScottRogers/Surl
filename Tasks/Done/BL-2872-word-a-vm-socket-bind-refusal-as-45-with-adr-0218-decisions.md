---
id: BL-2872
title: Word a VM socket bind refusal as (45) with ADR-0218 decisions 3 and 5 in FormatBindFailure
priority: Normal
assignee: Claude
pipeline: feature
depends-on: []
touches: [Application/Surl.Composition.UnitLibrary/SurlServerComposition.BindFailures.cs, Application/Surl.Composition.UnitTests/VmSocketBindFailureTests.cs]
requirement: none
created: 2026-12-12
completed: 2026-12-12
---
# BL-2872 — Word a VM socket bind refusal as (45) with ADR-0218 decisions 3 and 5 in FormatBindFailure

## Goal

`SurlServerComposition.FormatBindFailure` words each VM socket `ListenerBindFailure` as the `(45)` message ADR-0218 decisions 3 and 5 give, so `surl`, `Surl.Api` and `surl-mcp` all say it the same way.

## Context

Split out of BL-2845 (Surl.Networking), which throws `ListenerBindException` with `VmSocketUnsupported`, `VmSocketFamilyUnavailable` and `VmSocketServiceNotRegistered` but has no say in wording (ADR-0004 section 6: the networking project never picks a `SurlExitCode`). Today `FormatBindFailure` has no arm for a listen URL with `VmSocket` set, so every one falls to "Bind failed". Model: `FormatUnixSocketBindFailure` in `Application/Surl.Composition.UnitLibrary/SurlServerComposition.BindFailures.cs`. ADR-0218: `Documentation/Planning/Decisions/ADR-0218-surl-listens-on-a-hyper-v-socket-or-a-vsock.md`. The `Surl.Cli`/`ListenUrl.VmSocket` plumbing is BL-2846 and BL-2847; this task needs only `ListenUrl.VmSocket` (BL-2844, done).

## Acceptance criteria

- [x] `FormatBindFailure` for a `hyperv:` listen URL with `VmSocketUnsupported` returns `(45) Hyper-V sockets exist only on Windows`, and for a `vsock:` one `(45) vsock sockets exist only on Linux` (decision 3), each pinned by a fast test that passes on every platform.
- [x] `VmSocketFamilyUnavailable` returns `(45) The <family> address family is not available on this machine` with the decision 3 hint (`load the vsock modules` or `enable the Hyper-V feature`).
- [x] `VmSocketServiceNotRegistered` returns `(45) Could not bind hyperv:<vm>:<service>: <system message>; register the service GUID under GuestCommunicationServices first (see --aihelp listen-urls)` (decision 5).
- [x] The exit code for each is `SurlExitCode.BindFailed` (45), proven through `CommandLineRunner` or `ListenerStartReporter`; coverage and complexity gates hold.

## Notes

## Log

- 2026-12-12: Created.
- 2026-12-12: Coordinator removed the dependency on BL-2845, which was a cycle: BL-2845 is Blocked waiting on this task, and the listener code this task words already exists (BL-2698, BL-2699).
- 2026-12-12: Backlog -> Doing.
- 2026-12-12: Doing -> Done. VM socket bind refusals worded as (45) per ADR-0218 decisions 3 and 5
