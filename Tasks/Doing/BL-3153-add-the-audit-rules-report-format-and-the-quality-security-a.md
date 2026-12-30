---
id: BL-3153
title: Add the audit rules, report format and the quality, security and conformance auditors
priority: Normal
assignee: Claude
pipeline: docs
depends-on: [BL-3163]
touches: [Audit/Instructions, Audit/README.md, Audit/Audit.projitems, .claude/agents/audit-quality.md, .claude/agents/audit-security.md, .claude/agents/audit-conformance.md, .claude/Claude.projitems]
requirement: none
created: 2026-12-30
completed:
---
# BL-3153 — Add the audit rules, report format and the quality, security and conformance auditors

## Goal

Three read-only auditor agents exist for Surl, each with its method and one shared report format.

## Context

Model: Curl's `Audit/Instructions/` (`Auditor-Rules.md`, `Report-Format.md`, `Quality.md`, `Security.md`,
`Conformance.md`) and `.claude/agents/audit-*`. Rewrite for Surl: it is a server; conformance means pinned upstream
curl completes the exchange against surl (`Record-CurlExchange.ps1`, `UpstreamCurlBuilds.json`), never the Curl
port; security covers a hostile peer and secure-by-default options; use only tools that exist in this repository.
No speed or size comparison with curl.

## Acceptance criteria

- [ ] `Auditor-Rules.md` requires evidence and a reproduction for every finding, forbids edits, and forbids reading `Audit/Findings`, `Audit/Scorecards` and `Audit/PlantedDefects`.
- [ ] `Report-Format.md` defines the one JSON report block field by field.
- [ ] Each of the three methods names only commands and files that exist.
- [ ] Each agent has `tools: Read, Grep, Glob, Bash` and points at the rules and its method.
- [ ] `Audit/README.md` lists what now exists.

## Notes

## Log

- 2026-12-30: Created.
- 2026-12-30: Backlog -> Doing.
