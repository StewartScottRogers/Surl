---
id: BL-3227
title: Retry a failed source download in the upstream curl build scripts
priority: Normal
assignee: Claude
pipeline: direct
depends-on: []
touches: [Build-DebugUpstreamCurl.ps1, Build-OpenLdapUpstreamCurl.ps1]
requirement: none
created: 2026-12-31
completed: 2026-12-31
---
# BL-3227 — Retry a failed source download in the upstream curl build scripts

## Goal

A source download that times out once no longer fails the build.

## Context

PR 302 failed on a connection timeout to kerberos.org while `Build-OpenLdapUpstreamCurl.ps1` downloaded its sources (CI run 53024763524). Keep the same URLs and SHA-256 checks; add bounded retries (PowerShell 7 `Invoke-WebRequest -MaximumRetryCount`, or a loop, since a connection timeout may not be retried by that switch). No mirror.

## Acceptance criteria

- [x] Both scripts retry a failed download a bounded number of times and still verify each SHA-256.

## Notes

- Each script has `Save-SourceArchive`: 5 attempts, 15 seconds apart, a loop rather than `-MaximumRetryCount`. The file gets its final name only after a download completes. URLs and SHA-256 checks are unchanged.
- Shown with the function taken from each script, on loopback only: a closed port failed after 3 of 3 attempts and left no target file; a server that dropped the first connection was retried and the second answer saved. No curl was built.
- CI cache keys: the Debug build's key hashes `Build-DebugUpstreamCurl.ps1`, so CI rebuilds it. The OpenLDAP build's key (`.github/actions/upstream-curl/action.yml`) holds only the pinned SHA-256, not the script hash, so this change alone does not make CI rebuild it.

## Log

- 2026-12-31: Created.
- 2026-12-31: Backlog -> Doing.
- 2026-12-31: Doing -> Done. Both upstream curl build scripts retry a failed source download up to 5 times and still verify each SHA-256.
