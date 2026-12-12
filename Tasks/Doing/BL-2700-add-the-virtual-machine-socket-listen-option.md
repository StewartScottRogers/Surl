---
id: BL-2700
title: Add the virtual machine socket listen option
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2699]
touches: [Application/Surl.Cli.UnitLibrary/CommandLineOptions.cs, Application/Surl.Cli.UnitLibrary/SurlCommandLine.cs, Application/Surl.Cli.UnitLibrary/CLAUDE.md, Application/Surl.Cli.UnitTests/VmSocketOptionTests.cs, Application/Surl.Composition.UnitLibrary/SurlServerComposition.Start.cs, Application/Surl.Composition.UnitLibrary/CLAUDE.md]
requirement: none
created: 2026-12-11
completed:
---
# BL-2700 — Add the virtual machine socket listen option

## Goal

`surl --vm-socket hyperv:<vm id>:<service GUID> http://localhost/` (Windows) and `surl --vm-socket vsock:<cid>:<port> http://localhost/` (Linux) serve HTTP on the VM socket. The option uses ADR-0218's final name and grammar.

## Context

Source: `Z:\repos\Surly\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`, item 9. ADR-0218 (BL-2697) fixes the name, grammar, pairing and refusals. BL-2698 and BL-2699 built the endpoints. `--unix-socket` and `UnixSocketCombination` are the model.

## Acceptance criteria

- [ ] `VmSocketOptionTests` covers both families' grammar, pairing with listen URLs, and each refusal with its exit code and text.
- [ ] The composition binds the VM socket listener for the paired listen URL, and the status line shows what ADR-0218 says (a composition test with the fake listener factory).
- [ ] `AiHelpFactsTests` and `AiHelpTextTests` pass, and both `CLAUDE.md` files name the option.
- [ ] `dotnet build -warnaserror` is clean, the fast tests pass, and both libraries stay at 100% line and branch coverage.

## Notes

## Log

- 2026-12-11: Created.
- 2026-12-12: Backlog -> Doing.
