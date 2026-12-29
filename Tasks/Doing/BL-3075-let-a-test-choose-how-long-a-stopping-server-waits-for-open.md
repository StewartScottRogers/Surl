---
id: BL-3075
title: Let a test choose how long a stopping server waits for open connections
priority: High
assignee: Claude
pipeline: feature
depends-on: []
touches: [Foundation/Surl.Core.UnitLibrary, Foundation/Surl.Core.UnitTests, Application/Surl.Cli.UnitLibrary, Application/Surl.Cli.UnitTests, Application/Surl.Cli.Help.UnitLibrary, Application/Surl.Cli.Help.UnitTests, Application/Surl.Composition.UnitLibrary, Application/Surl.Composition.UnitTests, Application/Surl.Api, Application/Surl.Api.UnitTests, Application/Surl.Console, Application/Surl.Console.UnitTests, Application/Surl.Mcp.UnitLibrary, Application/Surl.Mcp.UnitTests]
requirement: FR-060
created: 2026-12-28
completed:
---
# BL-3075 — Let a test choose how long a stopping server waits for open connections

## Goal

A test that uses Surl as a stand-in stops its server in milliseconds when it wants to, even with a client still connected.

## Context

Found by BL-3073. A stopping server waits up to `ServingEngine.DefaultShutdownGracePeriod`, 5 s, for exchanges in flight. Both places in `ComposedServing` pass that constant, so no option, `Surl.Api` property or `-K` line can change it. A client that keeps its connection open is an exchange in flight: disposing a server with one HTTP/3 connection open took 4.9 to 5.1 s, and 3.1 s when the client had just closed (QUIC's draining period, which only the grace period's end cuts short, ADR-0196). HTTP clients pool their connections, so a test suite pays this on many disposals. Moving a manual clock avoids it, but a test with a real client runs on the real clock.

## Acceptance criteria

- [ ] An option sets the period, 0 included, through the command line, the `-K` file and `Surl.Api`, and through `surl-mcp` as its other server-wide options are. Its name, range and exit code for a bad value are in an ADR. The default stays 5 s and today's behaviour does not change without the option.
- [ ] With 0, a stop ends open connections at once: each protocol still sends its farewell where it can do so without waiting (GOAWAY, `CONNECTION_CLOSE`), and nothing is leaked. A finished exchange's events and stored changes are not lost.
- [ ] `Surl.Api` tests show a dispose with an open connection, over HTTP/1.1, HTTP/3 and one mail protocol, both with 0 and with the default, without a time limit a slow machine crosses.
- [ ] The Notes say, by measurement on the real clock, which protocols' idle connections wait out the period by default. An idle connection with no request in progress that waits for nothing is described there, not changed here.
- [ ] `--aihelp`, `--help`, the `Surl.Api` README and the stand-in wiki pages say what the option does and when a test wants it. Coverage of each library changed is 100% line and branch.

## Notes

## Log

- 2026-12-28: Created.
- 2026-12-28: Backlog -> Doing.
