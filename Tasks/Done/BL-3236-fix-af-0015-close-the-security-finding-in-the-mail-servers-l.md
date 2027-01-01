---
id: BL-3236
title: Fix AF-0015: close the security finding in the mail servers' line logging
priority: High
assignee: Claude
pipeline: direct
depends-on: []
touches: [Protocols/Mail/Surl.LineProtocol.UnitLibrary, Protocols/Mail/Surl.LineProtocol.UnitTests, Protocols/Mail/Surl.Protocol.Smtp.UnitLibrary, Protocols/Mail/Surl.Protocol.Smtp.UnitTests, Protocols/Mail/Surl.Protocol.Pop3.UnitLibrary, Protocols/Mail/Surl.Protocol.Pop3.UnitTests, Protocols/Mail/Surl.Protocol.Imap.UnitLibrary, Protocols/Mail/Surl.Protocol.Imap.UnitTests, Application/Surl.Cli.Help.UnitLibrary, Application/Surl.Cli.Help.UnitTests, Protocols/Http/Surl.Protocol.HttpProxy.UnitTests, Protocols/Proxy/Surl.Protocol.Socks.UnitTests, Documentation/Planning/Decisions]
requirement: none
created: 2027-01-01
completed: 2027-01-01
---
# BL-3236 — Fix AF-0015: close the security finding in the mail servers' line logging

## Goal

What AF-0015 reports no longer happens.

## Context

Read AF-0015 in `Audit/Findings` of the local `audit` branch, which is not pushed while the security findings are unfixed. Do not copy its reproduction or attack detail into this file, a commit message or a pull request.

## Acceptance criteria

- [x] A test named for the required behaviour fails without the fix and passes with it.
- [x] The finding's reproduction gives its expected result.

## Notes

A SASL exchange now withholds every client line from the line that starts it until the server answers with a line that is not a continuation (ADR-0183, amendment 10), in the SMTP, POP3 and IMAP logs and in the proxy tunnels. The help texts say so. A client that waits for each prompt is logged as before. Tests were seen to fail first for SMTP, POP3 and IMAP.

## Log

- 2027-01-01: Created.
- 2027-01-01: Backlog -> Doing.
- 2027-01-01: Doing -> Done. SMTP, POP3 and IMAP logs and proxy tunnels withhold every line of a SASL exchange
