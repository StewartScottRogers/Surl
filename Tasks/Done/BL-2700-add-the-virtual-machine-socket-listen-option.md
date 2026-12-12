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
completed: 2026-12-12
---
# BL-2700 — Add the virtual machine socket listen option

## Goal

`surl --vm-socket hyperv:<vm id>:<service GUID> http://localhost/` (Windows) and `surl --vm-socket vsock:<cid>:<port> http://localhost/` (Linux) serve HTTP on the VM socket. The option uses ADR-0218's final name and grammar.

## Context

Source: `Z:\repos\Surly\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`, item 9. ADR-0218 (BL-2697) fixes the name, grammar, pairing and refusals. BL-2698 and BL-2699 built the endpoints. `--unix-socket` and `UnixSocketCombination` are the model.

## Acceptance criteria

- [x] `VmSocketOptionTests` covers both families' grammar, pairing with listen URLs, and each refusal with its exit code and text.
- [x] The composition binds the VM socket listener for the paired listen URL, and the status line shows what ADR-0218 says (a composition test with the fake listener factory).
- [x] `AiHelpFactsTests` and `AiHelpTextTests` pass, and both `CLAUDE.md` files name the option.
- [x] `dotnet build -warnaserror` is clean, the fast tests pass, and both libraries stay at 100% line and branch coverage.

## Notes

Checked against the code as it is now (2026-12-12); BL-2846/BL-2847 delivered the option. No `VmSocketOptionTests.cs` exists: `CommandLineParserVmSocketTests` (Surl.Cli.UnitTests) is the equivalent coverage under another name.
- Grammar, pairing, refusals with exit code and text: `CommandLineParserVmSocketTests.Parse_VmSocketWithAnInvalidEndpoint_IsRefusedWithTheAddressReason` (both families), `Parse_HyperVWithAPort_ReadsTheTemplateService`, `Parse_VmSocketWithTwoListenUrls_IsRefused`, `..._IsRefusedAsUdp`, `..._Http3...`, `..._AProxyListenUrl...`, `..._WithAnotherEndpoint_IsRefusedInEitherOrder`, `..._WithNoListenUrl...`.
- Composition gap filled: `ComposedServingVmSocketTests.ServeAsync_VmSocket_BindsTheListenUrlOnTheEndpointAndNamesItOnTheStatusLine` (fake listener factory; status line `over vsock://local:5000`; status-line forms also in `ListenerStatusLineTests`). Also `VmSocketCompositionTests` (loosening warning), `VmSocketBindFailureTests` (exit 45 texts).
- `AiHelpFactsTests`/`AiHelpTextTests` pass; `Surl.Cli.UnitLibrary/CLAUDE.md` line 168 and `Surl.Composition.UnitLibrary/CLAUDE.md` line 47 name `--vm-socket`.

## Log

- 2026-12-11: Created.
- 2026-12-12: Backlog -> Doing.
- 2026-12-12: Doing -> Done. Delivered by BL-2838..2847; criteria checked and cited in Notes
