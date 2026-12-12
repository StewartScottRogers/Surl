---
id: BL-2825
title: Decide how a scripted route names interim responses (ADR-0201 amendment)
priority: Normal
assignee: Claude
pipeline: docs
depends-on: [BL-2816]
touches: [Documentation/Planning/Decisions/ADR-0201-a-test-scripts-http-answers-through-the-routes-store.md, Documentation/Planning/Decisions/README.md]
requirement: none
created: 2026-12-11
completed: 2026-12-12
---
# BL-2825 — Decide how a scripted route names interim responses (ADR-0201 amendment)

## Goal

ADR-0201 has a dated amendment that fixes how a test asks for interim (1xx) responses on a scripted route. It fixes the name and grammar of a new `add_route` argument, its limits and refusals, and how each HTTP version sends the result. BL-2826, BL-2827, BL-2828 and BL-2829 can then be built without a question.

## Context

BL-2816 (Done) made the answer writers send `HttpAnswer.InterimResponses` on HTTP/1.1, HTTP/2 and HTTP/3. Nothing outside tests sets that list yet. BL-2725 (resumable uploads) will send a `104`, and nothing will send any other 1xx. A stand-in needs more than that. A test of a client that handles `103 Early Hints` (RFC 8297), or the draft's `104`, has to make the server send one on purpose. Pinned upstream curl also has to be measured reading Surl's interim responses on HTTP/2 and HTTP/3 (BL-2829). `Record-CurlExchange.ps1` serves only HTTP/1.x, so those measurements need a live `surl` that sends 1xx responses on request.

Read before deciding:
- ADR-0201 decision 2, which says the configuration only grows and arguments are added, never repurposed.
- The 2026-12-11 amendment (BL-2609): a `--seed` item is at most 4096 characters, and `;`, `=` and `%` in a field are percent-encoded.
- `ScriptedResponseStoreRegistration.cs`, where the `headers` argument is "one `Name: value` per line".
- `Protocols/Http/Surl.HttpServing.UnitLibrary/HttpInterimResponse.cs` and the three writers named in BL-2816's Notes.

Oracle: the specifications. RFC 9110 section 15.2: a 1xx is never sent to an HTTP/1.0 client, and `101` is a protocol switch. RFC 9113 section 8.1 (an interim HEADERS without END_STREAM) and section 8.2.2 (no connection-specific fields). RFC 9114 section 4.1. RFC 8297 (`103`). No byte is pinned by this decision, so nothing is measured here. BL-2824 and BL-2829 measure pinned upstream curl 8.21.0. Never the Curl port (ADR-0003).

Points the amendment must settle:
- the argument's name, for example `interim`;
- its grammar as text in a `--seed` item and in JSON (how several responses and their fields are separated);
- the statuses allowed: whether `100` is allowed, `101` refused, `102`, `103`, `104` and other unassigned 1xx values;
- the most responses per route and the most fields per response;
- which fields are refused: the connection-specific and framing fields, with the same reserved-field rule as `headers` or a stricter one;
- what an HTTP/1.0 request gets (none, as `Http1AnswerWriter` already does);
- whether `list_routes` and the route's `StoreChangedEvent` show the interim responses;
- the `--aihelp http` wording BL-2828 adds.

Stand-in: the argument belongs to the existing `routes` store. Seed, reset, snapshot and restore work as ADR-0201 decision 7 already says, and no new event kind is added. State that in the amendment.

## Acceptance criteria

- [x] `Documentation/Planning/Decisions/ADR-0201-a-test-scripts-http-answers-through-the-routes-store.md` ends with a dated amendment headed with this task's ID, marked "Decided by Claude under Stewart's delegation", that settles every point listed in Context, each with its RFC section.
- [x] The amendment names the build tasks BL-2826 (the route book in `Surl.Protocol.Http`), BL-2827 (the `add_route` argument), BL-2828 (`--aihelp`) and BL-2829 (the upstream measurement), and what each must test.
- [x] The ADR-0201 row in `Documentation/Planning/Decisions/README.md` mentions the amendment in one clause.
- [x] If the decision changes what BL-2826 to BL-2829 must do, each of those tasks has a Log line saying so.

## Notes

## Log

- 2026-12-11: Created.
- 2026-12-12: Backlog -> Doing.
- 2026-12-12: Doing -> Done. ADR-0201 amendment 2026-12-12 fixes the interim argument; BL-2826 to BL-2829 carry it
