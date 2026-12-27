# Surl wiki

Cross-cutting explanations that belong to no single project, and the glossary. The wiki
lives in the repository, not in the GitHub Wiki, so it changes in the same pull request
as the code it describes.

| Page | What it covers |
| --- | --- |
| [Dark factory recipes](Dark-Factory-Recipes.md) | Retired: describes the `RunDarkFactory.cmd` shift script, not used since 2026-12-03 (Claude Code subagents work the board now). |
| [Setting up a new computer](New-Computer.md) | From bare Windows to green fast tests, then what publishing, recording upstream curl and working the board need; `Test-ComputerSetup.ps1` reports what is missing. |
| [Running the Surl repository](Running-The-Repository.md) | What a session has to know to work the board, merge and release from any computer: Stewart's standing choices, subagents, releasing, and the traps. |
| [Surl as a stand-in for tests](Surl-As-A-Stand-In.md) | Using Surl in place of a real server in integration tests: embedding, shared stores, observing, seeding, faults, hooks, the control endpoint, `Surl.Mcp` and the recipes. |
| [Surl as a stand-in for a log collector](Syslog-As-A-Stand-In.md) | Collecting syslog from a program under test and reading it from the message bus. |
| [Surl as a stand-in for a cache](Memcached-As-A-Stand-In.md) | Seeding and reading a memcached cache around a program under test, from the command line and from .NET. |
| [Native AOT, managed debugging and native debugging](Native-AOT-And-Debugging.md) | Building, packing, debugging and validating Surl for Native AOT: the `.snupkg` and Source Link of the packages, the native symbol archives, the scripts and CI jobs that check them, what stays a manual walk-through, and the Native AOT limits. |
| [Glossary](Glossary.md) | One term, one meaning, one name in code. Includes "Shared stores and the configuration command line": message bus, canonical topic, share, share access, mail domain, mail alias, catch-all, shared folder, account group and config file. |
