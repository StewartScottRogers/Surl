---
id: AF-0023
title: surl --aihelp listen-urls and the manual say every scheme but tftp listens on TCP; coap, coaps and wireguard are UDP, dns and syslog also UDP
auditor: truthfulness
severity: Medium
status: accepted
reason: Stewart accepted it on 2027-01-01, on the session's advice.
key: truthfulness:Application/Surl.Cli.Help.UnitLibrary/AiHelpProse/AiHelpProse.ListenUrls.cs:every-other-scheme-on-tcp-false-help
task: BL-3255
tasks: BL-3255
found: 2027-01-01
found-at: c9ba62cb12c41e8bac46b4e9bd8ba702d5790f1c
scorecard: 2027-01-01_0309.md
closed:
closed-how:
closed-by:
---
# AF-0023 - surl --aihelp listen-urls and the manual say every scheme but tftp listens on TCP; coap, coaps and wireguard are UDP, dns and syslog also UDP

## Summary

The truthfulness auditor reported this at severity Medium: surl --aihelp listen-urls and the manual say every scheme but tftp listens on TCP; coap, coaps and wireguard are UDP, dns and syslog also UDP

## Evidence

Location: `Application/Surl.Cli.Help.UnitLibrary/AiHelpProse/AiHelpProse.ListenUrls.cs:11`

The text says '`tftp` listens on UDP and every other scheme on TCP.' ManualText.ListenUrls.cs:23 says the same. A live surl with --allow-anonymous and coap://, syslog:// and dns:// listen URLs had UDP endpoints on all three ports and TCP listeners only on the syslog and dns ports. The next paragraph of the same page contradicts it by naming coap, coaps and dns as UDP schemes.

## Reproduction

Run from the repository root:

```powershell
Select-String -Path Application/Surl.Cli.Help.UnitLibrary/AiHelpProse/AiHelpProse.ListenUrls.cs,Application/Surl.Cli.Help.UnitLibrary/ManualText/ManualText.ListenUrls.cs -Pattern 'every other scheme on TCP' | ForEach-Object { "$($_.Filename):$($_.LineNumber)" }; Select-String -Path Protocols/*/Surl.Extended.Protocol.*.UnitLibrary/*Server.cs -Pattern 'class \w+ : IDatagramProtocolServer' | ForEach-Object { $_.Line.Trim() }
```

- Expected: No such statement while other schemes are served by datagram servers.
- Actual: AiHelpProse.ListenUrls.cs:11 and ManualText.ListenUrls.cs:23 make it; CoapProtocolServer, SecureCoapProtocolServer, DnsUdpProtocolServer, SyslogDatagramProtocolServer and WireGuardProtocolServer are datagram servers.

## Re-audits

## Log

- 2027-01-01: filed proposed.
- 2027-01-01: proposed -> accepted. Stewart accepted it on 2027-01-01, on the session's advice.
