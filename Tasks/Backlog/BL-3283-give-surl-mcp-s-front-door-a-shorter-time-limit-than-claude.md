---
id: BL-3283
title: Give surl-mcp's front door a shorter time limit than Claude Code's connect timeout
priority: Normal
assignee: Claude
pipeline: direct
depends-on: []
touches: [Application/Surl.Mcp, Application/Surl.Mcp.UnitTests, Documentation/Planning/Decisions]
requirement: none
created: 2027-01-02
completed:
---
# BL-3283 — Give surl-mcp's front door a shorter time limit than Claude Code's connect timeout

## Goal

When the server behind the front door hangs, the front door's off-line answer reaches Claude Code at its default connect timeout.

## Context

Found by BL-3277 on Claude Code 2.1.358: `FrontDoor.TimeLimit` is 30 s (ADR-0258 decision 2), the same as Claude Code's default MCP connect timeout (`MCP_TIMEOUT`). Claude Code gave up first and showed `surl-mcp` as failed without the explanation; with `MCP_TIMEOUT=60000` the explanation arrived. The compatibility standard, rule 1, asks for the explanation. Shorten only the handshake limit, amend ADR-0258, and merge the `hang` and `patient hang` runs of `Application/Surl.Mcp/Test-SurlMcpInClaudeCode.ps1` into one run at the default timeout; update the README's "Tested with Claude Code".

## Acceptance criteria

- [ ] The front door's handshake limit is shorter than 30 s, and a test pins it.
- [ ] `Test-SurlMcpInClaudeCode.ps1`'s `hang` run, at Claude Code's default timeout, checks that the off-line message reaches the model.

## Notes

Seen on 2027-01-02: three `surl-mcp-claude-test-*` folders of about 29 MB each stayed in the temporary folder; the script's cleanup ignores its own errors. Find why and remove them.

## Log

- 2027-01-02: Created.
