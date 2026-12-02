---
id: BL-2189
title: Re-state NFR-017 once every server bounds its limit refusal writes
priority: Low
assignee: Claude
pipeline: docs
depends-on: [BL-2191, BL-2192, BL-2215, BL-2216, BL-2218, BL-2212, BL-2213, BL-2214, BL-2178, BL-2179, BL-2180, BL-2181, BL-2182, BL-2183, BL-2184, BL-2185, BL-2186, BL-2187, BL-2188, BL-2196, BL-2197, BL-2199, BL-2200, BL-2207, BL-2210, BL-2211, BL-2205, BL-2225, BL-2206, BL-2262, BL-2263]
touches: [Documentation/Product/Requirements.md]
requirement: NFR-017
created: 2026-11-28
completed: 2026-12-02
---
# BL-2189 — Re-state NFR-017 once every server bounds its limit refusal writes

## Goal

NFR-017 in `Documentation/Product/Requirements.md` states the target the decision records give and a status that claims only checks that exist for every server's limit refusal writes.

## Context

Filed while working BL-2143 (2026-11-28), after a read-only audit found servers whose limit refusals are not bounded (BL-2191 to BL-2186) and two open questions (BL-2187, FTP; BL-2188, QUIC). This also depends on whatever implementation tasks BL-2187 and BL-2188 file (their Logs list the IDs): if one is not Done, this task waits for it or the status names it. A check across every server does not follow from per-server tests, and none exists today. Stand-in: nothing to add; documentation only.

## Acceptance criteria

- [x] NFR-017's target agrees with ADR-0006 section 5 and its amendments, any added by BL-2187 or BL-2188 included.
- [x] NFR-017's status claims only checks that exist and names the test classes per server; every named class exists.
- [x] The status is `Enforced by` an existing gate, or `Draft` with what it waits on in brackets.
- [x] The row says whether a check spanning every server exists.
- [x] The implementation tasks BL-2187 and BL-2188 filed are Done, or the status names them as what it waits on.
- [x] The file's `Last updated` date is that of the change.

## Notes

## Log

- 2026-11-28: Created.
- 2026-11-28: BL-2196 and BL-2197 added to depends-on (filed while working BL-2180).
- 2026-11-28: Added BL-2198 and BL-2199 to depends-on (filed while working BL-2178).
- 2026-11-28: BL-2198 dropped from depends-on as a duplicate of BL-2196; BL-2196, BL-2197 and BL-2199 remain.
- 2026-11-28: BL-2200 added to depends-on (filed while working BL-2179).
- 2026-11-28: BL-2204 and BL-2205 added to depends-on (filed while working BL-2187).
- 2026-11-28: BL-2207 added to depends-on (filed while working BL-2188).
- 2026-11-28: BL-2204 replaced in depends-on by BL-2210 and BL-2211, its split.
- 2026-11-28: BL-2195 replaced in depends-on by BL-2212, BL-2213 and BL-2214 (BL-2195 split after its run timed out).
- 2026-11-28: depends-on BL-2193 replaced by BL-2215, BL-2216, the tasks BL-2193 was split into.
- 2026-11-28: Depends on BL-2218 in place of BL-2194, which was split into BL-2217 and BL-2218.
- 2026-11-28: BL-2225 added to depends-on (filed while working BL-2217).
- 2026-11-29: Added BL-2206, and BL-2262 and BL-2263 (filed while working BL-2206), to depends-on.
- 2026-12-02: Backlog -> Doing.
- 2026-12-02: Doing -> Backlog. Lane 1 could not integrate: fast tests failed twice (Surl.Extended.Protocol.Nats.UnitTests: ServeAsync_PubWithoutVerboseMode_IsOnTheBusBeforeALaterConnectionsOneShotReadIsAnswered; then Surl.Extended.Protocol.Nats.UnitTests failed) after rebasing onto the other lanes' work. The work is on branch factory/BL-2189-lane-1-20261202-082039; start with git cherry-pick --no-commit factory/BL-2189-lane-1-20261202-082039 and fix it.
- 2026-12-02: Backlog -> Doing.
- 2026-12-02: Doing -> Backlog. Lane 2 could not integrate: fast tests failed twice (Surl.Extended.Protocol.Nats.UnitTests: ServeAsync_PubWithoutVerboseMode_IsOnTheBusBeforeALaterConnectionsOneShotReadIsAnswered; then Surl.Extended.Protocol.Nats.UnitTests: ServeAsync_PubWithoutVerboseMode_IsOnTheBusBeforeALaterConnectionsOneShotReadIsAnswered) after rebasing onto the other lanes' work. The work is on branch factory/BL-2189-lane-2-20261202-082039; start with git cherry-pick --no-commit factory/BL-2189-lane-2-20261202-082039 and fix it.
- 2026-12-02: Backlog -> Doing.
- 2026-12-02: Doing -> Done. NFR-017 re-stated: per-server test classes named (all exist), no spanning check yet, waits on BL-2315
