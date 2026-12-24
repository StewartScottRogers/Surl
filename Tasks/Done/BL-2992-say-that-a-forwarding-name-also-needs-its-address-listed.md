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
completed: 2026-12-24
---
# BL-2992 — Say that a forwarding name also needs its address listed

## Goal

Someone who lists a name with `--tcp-forwarding-destination` learns at the start that its address must be allowed too.

## Context

Surly's report 6 (https://github.com/StewartScottRogers/Surly/blob/master/Documentation/Bug-Reports/2026-12-24T0844-Surl-bug-report.md). The second check is meant: ADR-0051 Amendment 3 decision 3 says a listed name widens nothing, because its addresses must already pass. But the start warning says a client `may also open TCP connections to` the name, and `surl --aihelp ssh` gives `db.test:5432` as an example without a word about the address. Keep the check and correct the words. Not yet reproduced here.

## Acceptance criteria

- [x] The start warning for a listed name says that it works only when each address it resolves to is loopback or listed.
- [x] `surl --aihelp ssh`, `surl --aihelp security` and the manual say the same, with an example that lists a name and its address.
- [x] The `-v` log line of a refusal says which check refused it: the name was not listed, or its address was not.
- [x] New and changed code has 100% line and branch coverage, measured before this box is ticked.

## Notes

- A listed name's start warning now ends ", but only at an address it resolves to that is loopback or listed too".
- Box 1 says "each address it resolves to". The connector keeps the admitted addresses and refuses only when none is
  (`OriginResolution.AdmittedEndPoints`), so the words say what the code does: surl connects only to addresses that are
  loopback or listed. The check itself is unchanged.
- `-v` log, not listed: "SSH direct-tcpip to <target> refused: the host and port are neither loopback nor listed".
  Address check: "... refused: the host and port pass, but none of the addresses the host resolves to is loopback or listed".
- The client is told what it was before: reason 1 or 2 and the same descriptions.
- The target in these log lines, and in the "opened to" line, is now rendered (ADR-0006 section 3): the host is the
  client's text and was logged raw.
- ADR-0051 Amendment 3 decision 5 records the new warning words.
- The example was not run against a real name, and no upstream curl was run (curl has no jump-host client).
- Measured 2026-12-24 with `Measure-CodeQuality.ps1 -Library`: Surl.Composition, Surl.Cli.Help and Surl.Protocol.Ssh
  UnitLibrary each 100% line and 100% branch, 0 failing members. Surl.Api changed in a doc comment only.
- Whole fast suite: 40483 passed, 0 failed, 12 skipped; format and `-warnaserror` build clean.

## Log

- 2026-12-24: Created.
- 2026-12-24: Backlog -> Doing.
- 2026-12-24: Doing -> Done. A listed forwarding name's warning, the ssh and security help and the manual say its address must pass too, and the -v log says which check refused an open
