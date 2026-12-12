---
id: BL-2856
title: Answer a lock conflict on a descendant with RFC 4918's 207 multistatus instead of a plain 423
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2660]
touches: [Protocols/Http/Surl.WebDav.UnitLibrary, Protocols/Http/Surl.WebDav.UnitTests]
requirement: none
created: 2026-12-11
completed: 2026-12-11
---
# BL-2856 — Answer a lock conflict on a descendant with RFC 4918's 207 multistatus instead of a plain 423

## Goal

When the lock in the way is on a descendant of the Request-URI, the request is answered `207 Multi-Status` instead of `423`:
- for a `LOCK` with `Depth: infinity` on a collection, the multistatus names the locked descendant with `423` and the Request-URI with `424 Failed Dependency`;
- for a `DELETE` of a collection, it names the locked member with `423`, and nothing is deleted.

## Context

- BL-2660 (Done) left this out. Its Log says: "A descendant conflict is a plain 423, not section 9.10.6's 207". The library's `Protocols/Http/Surl.WebDav.UnitLibrary/CLAUDE.md` (the "Locks" paragraph) says the same. Both cite the wrong section. Read through rfc-editor.org on 2026-12-11, RFC 4918 section 9.10.6 ("LOCK Responses") only lists status codes. The rules are elsewhere:
  - **Section 9.10.3** ("Depth and Locking"): if the lock cannot be granted to all resources, the server "MUST return a Multi-Status response with a 'response' element for at least one resource that prevented the lock from being granted". It "SHOULD include a 'response' element for the Request-URI as well, with a 'status' element containing 424 Failed Dependency" when the failing resource is not the Request-URI.
  - **Section 9.10.9** gives the example: `207` with the child `403` and the collection `424`.
  - **Section 9.6.1** ("DELETE for Collections"): when a member cannot be deleted, none of its ancestors may be deleted, and a `207` names the member with its error, e.g. `423`.

  Re-read those sections verbatim at https://www.rfc-editor.org/rfc/rfc4918.txt before coding, and quote them in `## Notes`.
- Where the code is:
  - `LockAnswerer.Grant` answers `WebDavLockGrant.Conflict` with `WebDavWriteTarget.Locked(key)`, a plain `423` naming the Request-URI. `WebDavLockTable.TryGrant` does not say which held lock conflicted. It needs to, for example through an `out` of the conflicting lock, so the answer can tell a descendant's lock from one on or above the resource.
  - `DeleteAnswerer` calls `WebDavLockGuard.RefusalOf(…, WebDavWriteKind.RemovesTree, …)`, which answers `423` with `lock-token-submitted` naming the first blocking lock's key.
  - Build the multistatus with `MultistatusWriter.Write`.
- A conflict on the resource itself or on an ancestor stays the `423` it is today.
- A `MOVE` or `COPY` that meets a locked descendant is BL-2658's. Note in `## Notes` whether this task's helper suits it.
- Stand-in: no new store, event or fault. A refused request changes nothing, so it publishes no `StoreChangedEvent`.
- Oracle: specification (ADR-0210). No upstream curl part.

## Acceptance criteria

- [x] `LockAnswererTests`: an exclusive `Depth: infinity` `LOCK` on a folder whose member holds an exclusive lock answers `207`. Its body names the member's href with `HTTP/1.1 423 Locked` and the folder's href with `HTTP/1.1 424 Failed Dependency`, and no new lock is granted.
- [x] `LockAnswererTests`: a conflicting lock on the folder itself, or on its parent, still answers the plain `423` with `lock-token-submitted`.
- [x] `DeleteAnswererTests`: a `DELETE` of a folder whose member is locked, without the member's token, answers `207` naming the member with `423`. Every file under the folder still exists. With the token in `If`, the folder is deleted (`204`).
- [x] `## Notes` quotes the RFC 4918 sentences relied on, from sections 9.6.1, 9.10.3 and 9.10.9.
- [x] The library's `CLAUDE.md` "Locks" paragraph states the new answers and no longer cites section 9.10.6 for them.
- [x] `dotnet build Protocols/Http/Surl.WebDav.UnitTests -warnaserror` is clean, the fast tests pass, and `Measure-CodeQuality.ps1 -Library Surl.WebDav.UnitLibrary` reports 100% line and branch coverage.

## Notes

RFC 4918, read verbatim from https://www.rfc-editor.org/rfc/rfc4918.txt on 2026-12-11:

- Section 9.10.3: "If the lock cannot be granted to all resources, the server MUST return a Multi-Status response with a 'response' element for at least one resource that prevented the lock from being granted, along with a suitable status code for that failure (e.g., 403 (Forbidden) or 423 (Locked)). Additionally, if the resource causing the failure was not the resource requested, then the server SHOULD include a 'response' element for the Request-URI as well, with a 'status' element containing 424 Failed Dependency."
- Section 9.10.9 (example): `207 Multi-Status` with `<D:href>http://example.com/webdav/secret</D:href>` `HTTP/1.1 403 Forbidden`, then `<D:href>http://example.com/webdav/</D:href>` `HTTP/1.1 424 Failed Dependency`; "Note also that the a 'response' element for the Request-URI itself has been included as required."
- Section 9.6.1: "If any resource identified by a member URL cannot be deleted, then all of the member's ancestors MUST NOT be deleted"; "the response can be a 207 (Multi-Status) ... For example, the Multi-Status body could include a response with status 423 (Locked) if an internal resource was locked."; "424 (Failed Dependency) status codes SHOULD NOT be in the 207 (Multi-Status) response for DELETE."
- The RFC puts no `D:error` in the 207 body for either method, so the 207 bodies carry only `href` and `status` per response. The `lock-token-submitted` precondition stays in the plain 423 (sections 7.5, 9.6, 16).

Design: `WebDavLockTable.TryGrant` has an overload with `out IReadOnlyList<WebDavLock> conflicting` (the old signature delegates to it). `LockAnswerer` answers 207 only when every conflicting lock is below the Request-URI; a lock on the resource or above it is the plain 423 as before. `WebDavLockGuard.RefusalOf` gained `descendantLocksAsMultistatus` (default false, so MOVE, COPY, MKCOL, PROPPATCH are unchanged); `DeleteAnswerer` sets it. It names each locked member whose token `If` did not submit, once each, and not the folder itself. `WebDavWriteTarget.MultistatusOf` builds the body.

MOVE/COPY (BL-2658): the guard flag suits a `MOVE` source (section 9.9.4 also allows a 207 naming locked descendants); it is not turned on there, to keep this task to LOCK and DELETE. The hrefs of locked descendants are lock keys (no trailing slash), whether the member is a file or a folder.
## Log

- 2026-12-11: Created.
- 2026-12-11: Backlog -> Doing.
- 2026-12-11: Doing -> Done. LOCK on a folder with a locked descendant and DELETE of a folder holding a locked member answer RFC 4918's 207 (423 per locked descendant, 424 for the LOCK Request-URI) instead of a plain 423
