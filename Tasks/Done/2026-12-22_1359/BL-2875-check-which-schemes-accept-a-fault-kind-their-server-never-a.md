---
id: BL-2875
title: Check which schemes accept a --fault kind their server never applies, and refuse each in ConfiguredFaultReader's table
priority: Normal
assignee: Claude
pipeline: feature
depends-on: []
touches: [Application/Surl.Cli.UnitLibrary/ConfiguredFaultReader.cs, Application/Surl.Cli.UnitTests/CommandLineParserFaultTests.cs]
requirement: none
created: 2026-12-12
completed: 2026-12-12
---
# BL-2875 — Check which schemes accept a --fault kind their server never applies, and refuse each in ConfiguredFaultReader's table

## Goal

`surl --fault` refuses, at parse time with exit 2, every combination of a fault kind and a scheme whose server never applies that kind, so a test author is never left with a rule that silently does nothing.

## Context

BL-2868 (2026-12-12, 00e99dfee) added `ConfiguredFaultReader.KindsRefusedByScheme`, a table from a scheme to the fault kinds it never applies, with one row: `masque` to `out-of-space`. Its Notes list schemes that probably accept `out-of-space` and never apply it, because their servers have no store write: `webtransport`, `http-proxy`, `https-proxy`, `socks4`, `socks4a`, `socks5`, `socks5h`, `dns`, `telnet`, `grpc`, `grpcs` and `rtsp`. Nobody has checked that list against the servers, and other kinds (`refuse-login` on a scheme with no login, a reply shape on a scheme with no replies) may have the same gap.

## Acceptance criteria

- [x] For each registered scheme and each fault kind, the task's Notes record whether the scheme's server asks the fault plan for that kind, citing the code (the call site, or its absence).
- [x] Every combination the server never applies has a row in `KindsRefusedByScheme`, and a `CommandLineParserFaultTests` row proves its refusal text and exit 2.
- [x] No combination a server does apply is refused, proven by a test over the accepted combinations.
- [x] If `--aihelp` describes which kinds a scheme supports, it says the same as the table.
- [x] `Surl.Cli.UnitLibrary` measures 100% line and branch with `Measure-CodeQuality.ps1`, CA1502 at most 10.

## Notes

Checked 2026-12-12 against the servers' code. Every `FaultKind` is in `Foundation/Surl.Protocol.Abstractions.UnitLibrary/FaultKind.cs`: delay, drop, refuse-login, error, out-of-space.

- **delay, drop: applies to every scheme.** The serving engine asks at `FaultStage.Accept` for every exchange (`Foundation/Surl.Core.UnitLibrary/ServingEngine.cs:856`, delay at :864, drop at :889), whatever the scheme; the command stage is each server's own (`CommandStageFaults.cs:103`). No row.
- **error: applies to every registered scheme.** Each server has a command-stage `FaultPoint` and answers a `FaultKind.Error` rule, and each scheme has a `FaultReplyShapes` row: redis `RedisCommandFaults.cs:59`; ftp `FtpCommandResponder.Faults.cs:45`; smb `SmbCommandFaults.cs:64`; scp/sftp `SshCommandFaults.cs:166`; tftp `TftpCommandStageFault.cs:54`; coap `CoapRequestFaults.cs:67`; grpc `GrpcCallFaults.cs:77`; mcp `McpRequestFaults.cs:59`; signalr `SignalRInvocationFaults.cs:70`; socketio `SocketIoFaults.cs:62`; webtransport `WebTransportConnectFaults.cs:67`; masque `MasqueConnectFaults.cs:115`; http/https `HttpRequestAnswerer.Faults.cs:88`; http-proxy `ProxyCommandFault.cs:90`; rtsp `RtspRequestResponder.Faults.cs:87`; ws/wss `WebSocketUpgradeResponder.Faults.cs:20`; dns `DnsQueryFaults.cs:65`; dict `DictCommandFaults.cs:53`; gopher `GopherSelectorFaults.cs:58`; imap `ImapSession.Faults.cs:57`; pop3 `Pop3Session.Faults.cs:63`; smtp `SmtpSession.Faults.cs:46`; amqp `Amqp0BrokerConnection.Faults.cs:168`; amqp1 `Amqp1ContainerConnection.Faults.cs:62`; kafka `KafkaChosenErrorFault.cs:60`; mqtt5 `Mqtt5BrokerConnection.Faults.cs:78`; nats `NatsServerConnection.Faults.cs:53`; stomp `StompFrameFaults.cs:48`; xmpp `XmppStanzaFaults.cs:77`; ldap `LdapSession.Faults.cs:89`; mqtt `MqttPacketResponder.Faults.cs:81`; socks `SocksCommandFaults.cs:54`; telnet `TelnetLineFaults.cs:56`; az/abfs/abfss `AzureRequestFaults.cs:82`; gs `GcsRequestFaults.cs:108`; oci `OciRequestFaults.cs:78`; s3 `S3ChosenErrorFault.cs:91`. No row.
- **refuse-login: asked at `FaultStage.Login`** by `AuthenticationPolicy.IsRefusedByFaultAsync` (`Foundation/Surl.Authentication.UnitLibrary/AuthenticationPolicy.cs:369`, only for a login that names an account), `ExchangeTlsLoginJudge.cs:25` (TLS-SRP and Kerberos on a TLS connection), `CoapPreSharedKeyLoginJudge.cs:23` (coaps), `MasqueConnectFaults.cs:91`, `WireGuardProtocolServer.cs:180` and `OpenIdProviderAuthenticationSession.cs:61`.
  - Never asked, refused: `dict`, `gopher`, `tftp`, `telnet` (`ProtocolServerRegistration.MakesLogin = false`: no policy, and no TLS to carry TLS-SRP); `coap` (plain CoAP has no policy and no DTLS; the only coap login point is `coaps`'s PSK judge, `SecureCoapProtocolServer.cs:216`); `socks4`, `socks4a` (`SocksProxyAccounts.AllowAnonymousAsync` judges a login with no user name, which names no account, so `ConcludeCheckedLoginAsync` never asks; `SocksExchange.cs:145-152`).
  - Applies, not refused: every other scheme, each through the policy (http, https, ftp, imap, ldap, mqtt, pop3, rtsp, smb, smtp, scp, sftp, ws, socks5, socks5h and the extended ones) or its own judge.
  - Unsure, not refused: `gophers` (MakesLogin false, but implicit TLS, so TLS-SRP's `ExchangeTlsLoginJudge` can judge a login there); `dns` (UDP and TCP never log in, but DNS over HTTPS judges the HTTP session, `DnsOverHttpsHandler.cs:107`).
- **out-of-space: asked at `FaultStage.StoreWrite`** by the content store's uploads (`ContentStore.cs:1217`, `ContentUploadSession.cs:262`), the mail store's deliveries and appends (`MailboxStore.cs:529-862`), the message bus (`MessageBus.Events.cs:96`), Redis's keyspace (`RedisKeyspaceCommand.cs:72`) and AMQP 0-9-1's exchange table (`Amqp0BrokerConnection.StoreChanges.cs:47`).
  - Applies (a server writes to one): http, https, ftp, ftps, smb, smbs, scp, sftp, tftp (uploads); rtsp (RECORD, `RtspRequestResponder.Uploads.cs:109`, which BL-2868's list had wrong); smtp, smtps, imap, imaps (mail store); mqtt, mqtts, mqtt5, mqtt5s, mqtt5+ws, amqp, amqps, amqp1, amqp1s, kafka, kafkas, nats, natss, stomp, stomps (bus); redis, rediss; s3, az, abfs, abfss, gs, oci, mcp, mcps, coap, coaps (content store).
  - Never asked, refused: `dict`, `gopher`, `gophers`, `ws`, `wss` (read the content store only: `CopyFileBytesAsync`, `ListDirectory`); `pop3`, `pop3s` (only removes, and `Pop3StoreExchangeTests` pins that an out-of-space rule does not refuse a removal); `ldap`, `ldaps`, `xmpp`, `xmpps`, `dns`, `grpc`, `grpcs`, `signalr`, `signalrs`, `socketio`, `socketios`, `webtransport`, `http-proxy`, `https-proxy`, `socks4`, `socks4a`, `socks5`, `socks5h`, `telnet` (no content, mail or message store, bus or keyspace reference at all in their libraries); `masque` (BL-2868).
- The table is now 29 rows. `--aihelp` states no per-scheme kind support (`AiHelpProse.Testing.cs` says only that an `error` reply must fit its scheme's shape), so nothing there changes.
- Tests: `CommandLineParserFaultTests` has a row per kind of each of 17 sample refusals and `Parse_EveryServedSchemeAndStoreOrLoginKind_IsRefusedExactlyWhereTheServerNeverAppliesIt`, which walks every served scheme and accepts exactly those the table leaves out.
- Measured with `Measure-CodeQuality.ps1 -Library Surl.Cli.UnitLibrary`: line 100%, branch 100%, 0 failing members, worst CRAP 10, CA1502 within 10.

## Log

- 2026-12-12: Created.
- 2026-12-12: Backlog -> Doing.
- 2026-12-12: Doing -> Done. Checked every registered scheme; 29 rows now refuse out-of-space and refuse-login where the server never asks; measured Surl.Cli 100/100
