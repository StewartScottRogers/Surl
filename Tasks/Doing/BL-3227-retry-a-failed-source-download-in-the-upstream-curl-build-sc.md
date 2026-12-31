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
completed:
---
# BL-3227 — Retry a failed source download in the upstream curl build scripts

## Goal

A source download that times out once no longer fails the build.

## Context

PR 302 failed on a connection timeout to kerberos.org while `Build-OpenLdapUpstreamCurl.ps1` downloaded its sources (CI run 53024763524). Keep the same URLs and SHA-256 checks; add bounded retries (PowerShell 7 `Invoke-WebRequest -MaximumRetryCount`, or a loop, since a connection timeout may not be retried by that switch). No mirror.

## Acceptance criteria

- [ ] Both scripts retry a failed download a bounded number of times and still verify each SHA-256.

## Notes

## Log

- 2026-12-31: Created.
- 2026-12-31: Backlog -> Doing.
