# ADR-0236 — What proves a requirement upstream curl has no part in

- **Status:** Accepted
- **Date:** 2026-12-28
- **Decided by:** Claude under Stewart's delegation (root `CLAUDE.md`, "Decisions"), 2026-12-28,
  in BL-3067.
- **Amends:** the rule above the functional table of
  [the requirements](../../Product/Requirements.md). [ADR-0003](ADR-0003-upstream-curl-is-surls-only-oracle.md)
  is unchanged: upstream curl stays the only oracle for what curl sends and expects.

## Context

The functional table's `Draft` meant "not yet proved by a test that runs pinned upstream curl
against Surl". Some of the stand-in requirements of
[ADR-0124](ADR-0124-surl-is-a-stand-in-for-tests.md) are about things curl never sees: a hook that
runs inside the test's own process (FR-063), a seed that makes two runs answer alike (FR-064), a
snapshot of stores that curl has no client for (FR-061). No curl run could ever prove all of such a
row, so it would stay `Draft` for ever, however well it was tested.

## Decision

1. A functional requirement is proven by tests in `Surl.Conformance.UnitTests` that drive a real
   `surl`, `surl-mcp` or `Surl.Api` server, named in its `Proven by` status.
2. Where upstream curl speaks the protocol and can show the behaviour, pinned upstream curl sends the
   traffic.
3. A behaviour curl cannot show (in-process control, a store or a protocol curl has no client for) is
   shown through the host's own interface, with any client bytes written from the protocol's
   specification. Such a test needs no pinned build, and then is a fast test that CI runs on every
   platform.
4. A clause that is a property of the source rather than of a behaviour ("no static mutable state")
   is held by a named test that reads the source or the built assemblies, and the requirement's row
   says what that test cannot see.
5. A unit test of a library alone does not prove a requirement.

## Consequences

- FR-060, FR-061, FR-063 and FR-064 are `Proven by` named classes.
- Rows already `Proven by` are unchanged.

## Alternatives considered

- **Leave such rows `Draft` with a note.** `Draft` would then mean both "not tested" and "tested,
  but curl has no part", which no reader can tell apart.
- **Accept unit tests in `Surl.Api.UnitTests`.** They use in-memory seams in places, so they do not
  show that a composed server does it.
