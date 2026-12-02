---
id: BL-2243
title: Re-state NFR-012 from the code
priority: Normal
assignee: Claude
pipeline: docs
depends-on: [BL-2242]
touches: [Documentation/Product/Requirements.md]
requirement: NFR-012
created: 2026-11-29
completed:
---
# BL-2243 — Re-state NFR-012 from the code

## Goal

NFR-012 in `Documentation/Product/Requirements.md` says what the code does for the head timeout and either names the tests that hold it or names what is still missing.

## Context

ADR-0006 Amendment 6 (`Documentation/Planning/Decisions/ADR-0006-hardening-for-internet-facing-use.md`), built by BL-2245 to BL-2242. A first head is timed with `context.GetFirstHeadTimeLeft()`, later ones with `Limits.HeadTimeout`.

Stand-in: with a short `--head-timeout`, the drop time is exact on the injected `TimeProvider`; the row says so only as far as tests show it. No new store, event or fault.

Read the code, not only the tasks. Check these, seen on 2026-11-29 outside the amendment's task table:

- BL-2244: the IMAP server started a new head clock for each literal and later line of one command, against ADR-0055 decision 9. If that is not settled and built, say what it leaves open for NFR-012.
- The DICT, SSH and NATS servers time their first head with `Limits.HeadTimeout`. None of their listen URLs is TLS from the first byte (`natss` upgrades inside its head clock), so their clocks start where the engine's does; confirm that is still so.
- `Http2GatewayUpstreamTestCaseServer` in `Surl.Protocol.Http` reads an HTTP/2 preface and names no head timeout; say whether the row has to allow for it, and file a task if the code should change.

## Acceptance criteria

- [ ] NFR-012's target says what the code does: what the clock covers on a connection, the upgrade timeouts, and the exceptions of amendment 6 decision 5.
- [ ] Its status is "Enforced by" the `ci.yml` fast-test job naming existing tests, or "Draft" naming what is still missing, in a form the section preamble allows.
- [ ] Every test the row names exists in the repository.
- [ ] No file outside `Documentation/` and `Tasks/` changes.

## Notes

## Log

- 2026-11-29: Created.
- 2026-12-02: Backlog -> Doing.
- 2026-12-02: Doing -> Backlog. Lane 1 could not integrate: fast tests failed twice (Surl.Extended.Protocol.Nats.UnitTests failed; then Surl.Extended.Protocol.Nats.UnitTests: ServeAsync_PubWithoutVerboseMode_IsOnTheBusBeforeALaterConnectionsOneShotReadIsAnswered) after rebasing onto the other lanes' work. The work is on branch factory/BL-2243-lane-1-20261202-082039; start with git cherry-pick --no-commit factory/BL-2243-lane-1-20261202-082039 and fix it.
- 2026-12-02: Backlog -> Doing.
