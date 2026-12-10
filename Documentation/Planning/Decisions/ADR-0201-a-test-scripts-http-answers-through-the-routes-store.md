# ADR-0201 — A test scripts HTTP answers through the `routes` store

- **Status:** Accepted
- **Date:** 2026-12-10
- **Decided by:** Claude under Stewart's delegation (root `CLAUDE.md`, "Decisions"), 2026-12-10, in BL-2539, from the
  stand-in fitness audit's gap G1 (the REST and webhook fake). Builds on the stand-in principles of 2026-11-05
  ("Controllable", "Composable", "Configuration as data") and secure by default.
- **Builds on:** [ADR-0124](ADR-0124-surl-is-a-stand-in-for-tests.md) decisions 3 to 5,
  [ADR-0200](ADR-0200-the-shared-stores-are-an-open-extension-point-keyed-by-store-name.md) (stores and their generic
  operations).

## Context

Read from source on 2026-12-10:

- `Surl.Api`'s response override hook (`ResponseOverrideHook`, `SurlServerFaults.AddOverride`, ADR-0124 decision 5) is
  asked at fault points and answers a `SurlFault`, which `ToRule` turns into a fault rule through `--fault`'s own reader.
  It can therefore choose only what a fault rule can: an error status (`Reply`, an optional `body=` text), a delay, a drop.
  It is a .NET callback, so `surl`, the control endpoint and `surl-mcp` cannot reach it. The point it is asked at for HTTP
  is the command stage, which `HttpRequestAnswerer.AnswerChosenErrorAsync` asks after the login and before the content store,
  for every method, so an override can make a `POST` answer a chosen status, but with no body of its own, no header and no
  success shape beyond what a fault `error` rule writes (ADR-0186's text for the status).
- `HttpRequestAnswerer` answers `GET` and `HEAD` from the content store, `PUT` only under `--allow-uploads`, and every other
  method (`POST`, `PATCH`, `DELETE`, `OPTIONS`, `TRACE`, `CONNECT`) `405` with `Allow`, or `501` for an unknown one.
- The recording (`SurlServer.Exchanges`, `RecordExchanges`) holds wire bytes, so a request body is readable from it only with
  recording on; no host reads a request body back as data.
- Stores (ADR-0200) are reached by every host through generic operations: `--seed store:operation`, `Surl.Api`'s
  `RunStoreOperationAsync`, the control endpoint's store routes and `surl-mcp`'s `run_store_operation`; reset, snapshot and
  restore of a chosen store are generic too.

## Decision

1. **The scripted answers are a store, `routes`, not the hook made data.** A new built-in store, named `routes`
   (not one of `StoreKind`'s thirteen, which stay frozen), is held by an instance that serves an `http` or `https` listen
   URL. Being a store, it is seedable at start, resettable between tests, snapshottable and restorable, observable, and
   reached by every host with no new option and no new host code. The hook stays what it is.
2. **Operations.** `add_route` (seed), `list_routes` (list), `read_requests` (read). `add_route` takes `method` and
   `path` (required), `status` (200 to 599, default 200), `body` (UTF-8 text), `content_type`, `headers` (one
   `Name: value` per line), `times` and `keep_on_reset`. A route the store cannot hold (a bad method or path, a status outside
   200 to 599, a body for 204, 205 or 304, a reserved or malformed header, a body past 1 MiB, more than 1000 routes) is the
   store's own refusal, with the text of the cause. The configuration only grows: later operations and arguments are added,
   none repurposed.
3. **Matching.** Routes are tried in the order added; the first whose method matches (a method token, or `*` for all; a `GET`
   route also answers `HEAD`) and whose path pattern matches (the request path without its query; literal text in which `*`
   matches any run of characters, `/` included) and which has answers left (`times`) answers. A request no route matches is
   answered exactly as before.
4. **Precedence.** After the login (a scripted answer is never given to a client the policy refuses), after a fault rule's
   chosen error and the other command-stage faults (faults win over scripts), after the upload limit, and before the
   content store and method dispatch (a `GET` route replaces a file; a `POST`, `PATCH`, `DELETE`, `OPTIONS`, `TRACE` or `PUT`
   route replaces the `405` or the upload). The content store answers when no script matches. A login that binds the body (a
   Digest `auth-int`-like check) reads the body first, so its scripted request is recorded with an empty body.
5. **Off unless asked.** With no route the store is empty and every answer is as it always was; nothing is added to any
   existing option's behaviour. Writes still need a login unless `--allow-anonymous`, as for every answer.
6. **Reading back.** Each request a route answered is kept (route ID, method, target, header fields, body up to 1 MiB with a
   truncated flag, the 1000 newest) and `read_requests` returns them oldest first. The values of `Authorization` and
   `Proxy-Authorization` are replaced by `redacted`, as the exchange log does (ADR-0182). Only requests a route answered are
   kept; the recording stays the record of every exchange.
7. **Events, reset, snapshot.** An `add_route` publishes a `StoreChangedEvent` (`routes`, `Seeded`, the route ID, the body's
   size); reset (`Reset`) drops every route not seeded with `keep_on_reset` (kept ones get their `times` back) and every
   recorded request; snapshot and restore (`Restored`) take and put back routes, what is left of their counts and the
   requests, its size the sum of their bodies.
8. **Every HTTP version.** The one `ScriptedHttpResponses` of the instance is given to the HTTP/1.x and HTTP/2 server (`http`,
   `https`, `h2c`) and to the HTTP/3 server, so the same routes answer on each.
9. **Where it lives.** `ScriptedHttpResponses`, `ScriptedHttpRoute` and `ScriptedHttpRequest` are in
   `Surl.Protocol.Http.UnitLibrary` (the book, thread-safe, with no store concept); `ScriptedResponseStoreRegistration` in
   `Surl.Composition` joins it to the registry and describes the operations as data; `HttpRequestAnswerer` asks it.

## Consequences

- Not built in this decision, to be filed when asked for: binary bodies (`body_bytes`), response delays and sequences beyond
  `times`, matching on header or body, templated bodies, removing a single route (reset is by store).
- A test that wants a different answer per call adds routes with `times`, which are matched in order.
- `Surl.Api` gains no typed member; it reaches the store through `RunStoreOperationAsync` and `DescribeStores`.
