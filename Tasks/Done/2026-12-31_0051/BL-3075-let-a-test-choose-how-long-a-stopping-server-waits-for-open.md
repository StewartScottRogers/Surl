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
completed: 2026-12-28
---
# BL-3075 — Let a test choose how long a stopping server waits for open connections

## Goal

A test that uses Surl as a stand-in stops its server in milliseconds when it wants to, even with a client still connected.

## Context

Found by BL-3073. A stopping server waits up to `ServingEngine.DefaultShutdownGracePeriod`, 5 s, for exchanges in flight. Both places in `ComposedServing` pass that constant, so no option, `Surl.Api` property or `-K` line can change it. A client that keeps its connection open is an exchange in flight: disposing a server with one HTTP/3 connection open took 4.9 to 5.1 s, and 3.1 s when the client had just closed (QUIC's draining period, which only the grace period's end cuts short, ADR-0196). HTTP clients pool their connections, so a test suite pays this on many disposals. Moving a manual clock avoids it, but a test with a real client runs on the real clock.

## Acceptance criteria

- [x] An option sets the period, 0 included, through the command line, the `-K` file and `Surl.Api`, and through `surl-mcp` as its other server-wide options are. Its name, range and exit code for a bad value are in an ADR. The default stays 5 s and today's behaviour does not change without the option.
- [x] With 0, a stop ends open connections at once: each protocol still sends its farewell where it can do so without waiting (GOAWAY, `CONNECTION_CLOSE`), and nothing is leaked. A finished exchange's events and stored changes are not lost.
- [x] `Surl.Api` tests show a dispose with an open connection, over HTTP/1.1, HTTP/3 and one mail protocol, both with 0 and with the default, without a time limit a slow machine crosses.
- [x] The Notes say, by measurement on the real clock, which protocols' idle connections wait out the period by default. An idle connection with no request in progress that waits for nothing is described there, not changed here.
- [x] `--aihelp`, `--help`, the `Surl.Api` README and the stand-in wiki pages say what the option does and when a test wants it. Coverage of each library changed is 100% line and branch.

## Notes

The option is `--shutdown-grace <seconds>` / `SurlServerOptions.ShutdownGracePeriod` (ADR-0237).

Measured 2026-12-28 on the real clock (Windows, loopback, one `Surl.Api` server each), seconds to dispose.

| Client and connection | Default (before and after) | `--shutdown-grace 0` |
| --- | --- | --- |
| Idle TCP, sends nothing, closes on FIN: every TCP scheme | 5.00 to 5.08 | 0.00 to 0.07 |
| Idle TCP, client never closes: plaintext from the first byte (dict ftp gopher http imap ldap mqtt pop3 rtsp scp sftp smb smtp socks5 telnet ws amqp amqp1 grpc kafka mcp memcached mqtt5 mqtt5+ws nats redis abfs signalr socketio stomp syslog xmpp) | 7.00 to 7.04 | 0.00 to 0.02 |
| Idle TCP, client never closes: TLS from the first byte, handshake not started (ftps gophers https imaps ldaps mqtts pop3s smbs smtps wss amqps amqp1s grpcs gs kafkas memcacheds mqtt5s oci rediss s3 az stomps xmpps) | 5.00 to 5.02 | 0.00 |
| `HttpClient` pooled connection, HTTP/1.1, HTTP/2, HTTP/3 | 7.03, 5.12, 5.02 | 0.00, 0.01, 0.01 |
| One datagram sent (tftp dns coap syslog; measured after only) | 5.00 to 5.02 | 0.00 |

`syslogs` was not measured. So every protocol measured waits out the period on an idle connection by
default; none is changed here.

## Log

- 2026-12-28: Created.
- 2026-12-28: Backlog -> Doing.
- 2026-12-28: Doing -> Done. --shutdown-grace and SurlServerOptions.ShutdownGracePeriod choose the shutdown grace period (ADR-0237)
