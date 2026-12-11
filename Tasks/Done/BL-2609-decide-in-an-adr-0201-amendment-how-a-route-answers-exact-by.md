---
id: BL-2609
title: Decide in an ADR-0201 amendment how a route answers exact bytes and how Surl.Api and surl-mcp seed routes at start
priority: High
assignee: Claude
pipeline: docs
depends-on: []
touches: [Documentation/Planning/Decisions/ADR-0201-a-test-scripts-http-answers-through-the-routes-store.md]
requirement: none
created: 2026-12-11
completed: 2026-12-11
---
# BL-2609 — Decide in an ADR-0201 amendment how a route answers exact bytes and how Surl.Api and surl-mcp seed routes at start

## Goal

ADR-0201 gains an amendment that settles three things: how an `add_route` answer carries an exact byte body, how `Surl.Api` seeds routes from `SurlServerOptions` at start, and how `surl-mcp`'s `start_server` does the same.

## Context

Source: the Surly book's request list, `Z:\repos\Surly\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`, item 2. Eight recipes wait on it: GraphQL, JSON-RPC, Connect RPC and OTLP export, each with an agent twin.

What exists already, read from source on 2026-12-11:
- The `routes` store (ADR-0201, BL-2539, after v0.1.18) answers any method and path with a status, a content type, a UTF-8 `body` and extra `headers`.
- `surl` reaches it through `--seed routes:add_route;...`.
- `Surl.Api` reaches it through `RunStoreOperationAsync` after start. `SurlServerOptions` has no seed member: `Application/Surl.Api/CLAUDE.md` says "There is no `--seed` equivalent in SurlServerOptions".
- `surl-mcp` reaches it through `run_store_operation` and through `--seed` words in `start_server`'s `arguments`.

What is missing:
- A byte-exact body. Connect RPC's binary envelopes need one. ADR-0201's Consequences already name `body_bytes` as a later addition.
- A typed start-time seed in `Surl.Api`.
- A typed start-time seed field in `start_server`.

Oracle: upstream curl. The pinned upstream curl 8.21.0 reference build is listed in `UpstreamCurlBuilds.json` (SHA-256 0E773709...8778). Its `--help all`, read 2026-12-11, has `-d`, `--data-binary`, `--json` and `-H`, so it makes every one of these POSTs itself. The expected bytes are measured from it (BL-2615). The book's Python stand-ins are not references.

Configuration as data: the model only grows. Add arguments; do not repurpose `body`.

## Acceptance criteria

- [x] ADR-0201 gains a dated amendment, "Decided by Claude under Stewart's delegation". It adds `add_route`'s `body_base64` argument (`StoreArgumentType.Bytes`; given beside `body` it is the store's refusal; base64 text in a `--seed` item), and keeps the 1 MiB body limit.
- [x] The amendment decides `SurlServerOptions.Seeds`, an `IList<string>` whose items are each one `--seed` value, composed by `SurlServerArguments.Compose` as `--seed` words. It also decides `start_server`'s `seeds` field, an array of the same strings, and where each sits among the existing members.
- [x] The amendment states whether a body read from a local file (`body_file`) is added, and why. It weighs `surl-mcp`'s path confinement (`PathConfinement`, `CommandLinePathMembers`), which a path inside a `--seed` item would get round.
- [x] The amendment states how the RateLimit recipe's quota is scripted with routes as they stand (`times`, then a `429` route with `RateLimit` and `RateLimit-Policy` headers). It also states that the OTLP recipes' `200` is a route until the receiver of ADR-0212 lands.

## Notes

## Log

- 2026-12-11: Created.
- 2026-12-11: Backlog -> Doing.
- 2026-12-11: Doing -> Done. ADR-0201 amendment 2026-12-11 decides body_base64, SurlServerOptions.Seeds and start_server seeds; follow-on tasks adjusted
