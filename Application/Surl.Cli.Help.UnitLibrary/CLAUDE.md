# Surl.Cli.Help.UnitLibrary

Surl's help texts: `--help`, `--aihelp`, `--manual`, `--version` and the exit-code guidance (ADR-0206 decision 5). It references `Surl.Cli.UnitLibrary` one way; `Surl.Cli` never references it.

- `HelpText`, `HelpLayout` and `HelpAnswer` (`--help`), `AiHelpText`, `AiHelpTopics`, `AiHelpTopic`, `AiHelpProse` (one file per topic under `AiHelpProse/`), `AiHelpExamples` (one file per topic under `AiHelpExamples/`), `AiHelpExample` and `AiHelpExamplePrecondition` (`--aihelp`), `ManualText` (one file per section under `ManualText/`), `ExitCodeGuidance` and `ExitCodeGuidanceTable`, `VersionText`. Namespace `Surl.Cli.Help`.
- `OptionHelp`, `HelpCategories` and `HelpCategory` stay in `Surl.Cli`, because the option table uses them.
- The hosts render: `CommandLineRunner` in `Surl.Console` and `AiHelpResourceProvider` in `Surl.Mcp.UnitLibrary` reference this library and turn `CommandLineParseResult.Request` into text. `Surl.Control.UnitTests` uses `AiHelpText` too.
- Root `CLAUDE.md`'s `--aihelp` convention names the completeness tests in `Surl.Cli.Help.UnitTests`: `AiHelpFactsTests`, `AiHelpTextTests` and `ManualTextTests` fail when an option, a topic or a `SurlExitCode` member has no help.
- A help edit rebuilds this library, `Surl.Console` and `Surl.Mcp.UnitLibrary` and what references them, not `Surl.Composition`.

It is held to the same quality gates as every library.
