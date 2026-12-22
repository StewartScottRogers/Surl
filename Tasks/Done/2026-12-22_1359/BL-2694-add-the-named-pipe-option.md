---
id: BL-2694
title: Add the --named-pipe option
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2693]
touches: [Application/Surl.Cli.UnitLibrary/CommandLineOptions.cs, Application/Surl.Cli.UnitLibrary/SurlCommandLine.cs, Application/Surl.Cli.UnitLibrary/CLAUDE.md, Application/Surl.Cli.UnitTests/NamedPipeOptionTests.cs, Application/Surl.Composition.UnitLibrary/SurlServerComposition.Start.cs, Application/Surl.Composition.UnitLibrary/CLAUDE.md]
requirement: none
created: 2026-12-11
completed: 2026-12-12
---
# BL-2694 — Add the --named-pipe option

## Goal

On Windows, `surl --named-pipe surl-test --directory site http://localhost/` serves HTTP on `\\.\pipe\surl-test`, and the status line names the pipe. The option uses ADR-0217's final name.

## Context

Source: `Z:\repos\Surly\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`, item 8. ADR-0217 (BL-2692) fixes the name, grammar, pairing rules and refusals. BL-2693 built the listener. `--unix-socket` and `UnixSocketCombination` are the model for the option and its pairing with a listen URL. `SurlServerComposition.Start.cs` is where listeners are bound.

## Acceptance criteria

- [x] `NamedPipeOptionTests` covers the valid forms, pairing with each listen URL kind ADR-0217 allows, and each refusal with its exit code and text, including the one for a platform ADR-0217 refuses.
- [x] The composition binds the pipe listener for the paired listen URL, and the status line and `BoundUrls` show what ADR-0217 says (a composition test with the fake listener factory).
- [x] `AiHelpFactsTests` and `AiHelpTextTests` pass, and both `CLAUDE.md` files name the option.
- [x] `dotnet build -warnaserror` is clean, the fast tests pass, and both libraries stay at 100% line and branch coverage.

## Notes

Found mostly done by BL-2838/2839/2840/2841; verified against the code on 2026-12-12 and the gaps filled.

- Criterion 1: the tests the criterion calls `NamedPipeOptionTests` are `CommandLineParserNamedPipeTests` in `Surl.Cli.UnitTests` (the
  name `CommandLineParserVmSocketTests` set; no file of the old name is wanted). Valid forms: `Parse_NamedPipe_SetsThePipeOnTheListenUrl`,
  `Parse_NamedPipeAfterTheListenUrl_SetsItAsWell`, `Parse_NamedPipeName_IsReadAsTheAddressReadsIt` (full name, any case, `*`),
  `Parse_NamedPipeGivenTwice_TheLastWins`. Pairing: `Parse_NamedPipeWithAStreamScheme_IsServedOnThatSchemesListenUrl` (added here;
  http, https, ftp, smtp, imap, ws). Refusals, each FailedInit with the try-help line: `..WithoutItsArgument_IsRefused`,
  `..WithAnInvalidName_IsRefusedWithTheAddressReason`, `..WithANameOver256Characters_IsRefused`, `..WithTwoListenUrls_IsRefused`,
  `..WithAUdpScheme_IsRefusedAsUdp`, `..WithHttp3_IsRefusedAsUdp`, `..WithAProxyListenUrl_IsRefusedAsAProxy`,
  `..WithAUnixSocket_IsRefusedInEitherOrder`, `..WithNoListenUrl_IsRefusedForTheMissingUrl`. The platform refusal (exit 45) is
  `CommandLineRunnerNamedPipeTests.RunAsync_NamedPipeOffWindows_ExitsWithBindFailedAndSaysWhy` (Surl.Console.UnitTests) and
  `SurlServerCompositionTests.FormatBindFailure_NamedPipe_SaysWhyThePipeCouldNotBeBound`; `NamedPipeBindRulesTests` in Surl.Networking.
- Criterion 2 (gap filled): `ComposedServingNamedPipeTests.ServeAsync_NamedPipe_BindsTheListenUrlOnThePipeAndNamesItOnTheStatusLine`
  (fake listener factory: the bound listen URL holds the pipe, `Listening on http://localhost:80/ over npipe:////./pipe/surl-test`) and
  `..ServeAsync_NamedPipeThePlatformRefuses_ReportsTheBindFailure..`. The status line itself: `ListenerStatusLineTests.Format_NamedPipeListenUrl_*`;
  `BoundNamedPipe`: `SurlServerTests.BoundNamedPipe_*` (Surl.Api.UnitTests).
- Criterion 3: `AiHelpFactsTests`/`AiHelpTextTests` pass (whole fast suite). `Surl.Cli.UnitLibrary/CLAUDE.md` already named the option;
  `Surl.Composition.UnitLibrary/CLAUDE.md` now does (added here).
- Criterion 4: no production code changed, so coverage is unchanged; build and fast suite results are in the integration report.
## Log

- 2026-12-11: Created.
- 2026-12-12: Backlog -> Doing.
- 2026-12-12: Doing -> Done. Option already built by BL-2838/2839/2840; composition test, scheme pairing test and Composition CLAUDE.md added
