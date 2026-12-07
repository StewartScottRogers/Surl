---
id: BL-2457
title: Correct the test statements in the Surl.Console and Surl.Api CLAUDE.md files for loopback and temp-directory fast tests
priority: Normal
assignee: Claude
pipeline: docs
depends-on: []
touches: [Application/Surl.Console/CLAUDE.md, Application/Surl.Api/CLAUDE.md]
requirement: none
created: 2026-12-07
completed: 2026-12-07
---
# BL-2457 — Correct the test statements in the Surl.Console and Surl.Api CLAUDE.md files for loopback and temp-directory fast tests

## Goal

The "how it is tested" statements of `Surl.Console` and `Surl.Api` say which of their tests
open loopback sockets or touch a temp directory as fast tests, as the code now does.

## Context

The test rule changed on 2026-12-07 (`.claude/rules/testing.md`): loopback sockets and a
test's own temp directory are fast tests. Two project documents still describe the old rule:

- `Application/Surl.Console/CLAUDE.md:285-287` - "the real-socket and real-disk paths are
  `[TestCategory("Integration")]`". False now: `LogFileTests` is fast since BL-2451 (commit
  6b5b028af dropped `LogFile.Open`'s coverage exclusion), and `CommandLineRunnerProxyTests`,
  `CommandLineRunnerSocksTests` and `CommandLineRunnerUnixSocketTests` open real loopback or
  Unix sockets with no `Integration` category. Only `CommandLineRunnerAuthenticationTests`,
  `CommandLineRunnerConfigFileTests` and `ProgramTests` still carry `Integration` tests.
- `Application/Surl.Api/CLAUDE.md:147` - "`Application/Surl.Api.UnitTests`, with no network and
  no disk ... the tests start servers through `ApiTestSeams`". False:
  `SurlServerTests.KafkaOverTls.cs:16` (BL-2444), `SurlServerTests.SelfSignedCertificate.cs:14`
  and `SurlServerTests.cs:65` call the public `SurlServer.StartAsync(options, token)`, which uses
  `SurlServerHostSeams.Production` (`Application/Surl.Api/SurlServer.cs:434`), and the Kafka test
  connects a `TcpClient` and `SslStream` to the bound loopback port.

Read each test class named before writing; state only what the code does.

## Acceptance criteria

- [x] `Application/Surl.Console/CLAUDE.md` no longer says the real-socket and real-disk paths are
      all `Integration`; it says which are fast (loopback sockets, a test's own temp directory)
      and which stay `Integration` and why, pointing to `.claude/rules/testing.md` for the rule.
- [x] `Application/Surl.Api/CLAUDE.md`'s "How it is tested" says most tests use `ApiTestSeams`
      and that the tests naming the production seams bind loopback sockets as fast tests, naming
      `SurlServerTests.KafkaOverTls.cs` as an example; the words "with no network" are gone or
      qualified as "no network beyond loopback".
- [x] Every test class named in either file exists under the stated category
      (`grep -l 'TestCategory("Integration")'` agrees).

## Notes

Found by the align-and-document audit of 2026-12-07 (changes since 2026-12-05).

## Log

- 2026-12-07: Created.
- 2026-12-07: Backlog -> Doing.
- 2026-12-07: Doing -> Done. Console and Api CLAUDE.md test statements name the fast loopback and temp-directory tests and the Integration ones
