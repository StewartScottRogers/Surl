---
id: BL-2992
title: Say that a forwarding name also needs its address listed
priority: Normal
assignee: Claude
pipeline: direct
depends-on: []
touches: [Application/Surl.Composition.UnitLibrary/TcpForwardingComposition.cs, Application/Surl.Cli.Help.UnitLibrary/AiHelpProse/AiHelpProse.Ssh.cs, Application/Surl.Cli.Help.UnitLibrary/AiHelpProse/AiHelpProse.Security.cs, Application/Surl.Cli.Help.UnitLibrary/ManualText, Application/Surl.Cli.Help.UnitLibrary/AiHelpExamples/AiHelpExamples.Ssh.cs, Application/Surl.Cli.Help.UnitTests, Application/Surl.Composition.UnitTests/TcpForwardingCompositionTests.cs, Protocols/FileTransfer/Surl.Protocol.Ssh.UnitLibrary, Protocols/FileTransfer/Surl.Protocol.Ssh.UnitTests, Application/Surl.Api/SurlServerOptions.cs, Documentation/Planning/Decisions/ADR-0051-the-ssh-transport-host-keys-and-user-authentication.md]
requirement: none
created: 2026-12-24
completed:
---
# BL-2992 — Say that a forwarding name also needs its address listed

## Goal

Someone who lists a name with `--tcp-forwarding-destination` learns at the start that its address must be allowed too.

## Context

Surly's report 6 (https://github.com/StewartScottRogers/Surly/blob/master/Documentation/Bug-Reports/2026-12-24T0844-Surl-bug-report.md). The second check is meant: ADR-0051 Amendment 3 decision 3 says a listed name widens nothing, because its addresses must already pass. But the start warning says a client `may also open TCP connections to` the name, and `surl --aihelp ssh` gives `db.test:5432` as an example without a word about the address. Keep the check and correct the words. Not yet reproduced here.

## Acceptance criteria

- [ ] The start warning for a listed name says that it works only when each address it resolves to is loopback or listed.
- [ ] `surl --aihelp ssh`, `surl --aihelp security` and the manual say the same, with an example that lists a name and its address.
- [ ] The `-v` log line of a refusal says which check refused it: the name was not listed, or its address was not.
- [ ] New and changed code has 100% line and branch coverage, measured before this box is ticked.

## Notes

## Log

- 2026-12-24: Created.
- 2026-12-24: Backlog -> Doing.
