---
id: BL-3255
title: Fix AF-0023: surl --aihelp listen-urls and the manual say every scheme but tftp listens on TCP; coap, coaps and wireguard are UDP, dns and syslog also UDP
priority: Normal
assignee: Claude
pipeline: docs
depends-on: []
touches: [Application/Surl.Cli.Help.UnitLibrary/AiHelpProse/AiHelpProse.ListenUrls.cs]
requirement: none
created: 2027-01-01
completed: 2027-01-01
---
# BL-3255 — Fix AF-0023: surl --aihelp listen-urls and the manual say every scheme but tftp listens on TCP; coap, coaps and wireguard are UDP, dns and syslog also UDP

## Goal

The defect the audit office reported as AF-0023 is fixed: its reproduction no longer reproduces, so a re-audit can close the finding.

## Context

Filed from audit finding AF-0023 (Medium, truthfulness auditor), which Stewart accepted. The finding is `Audit/Findings/AF-0023-surl-aihelp-listen-urls-and-the-manual-say-every-scheme-but.md` on the `audit` branch.

Location: `Application/Surl.Cli.Help.UnitLibrary/AiHelpProse/AiHelpProse.ListenUrls.cs:11`

The text says '`tftp` listens on UDP and every other scheme on TCP.' ManualText.ListenUrls.cs:23 says the same. A live surl with --allow-anonymous and coap://, syslog:// and dns:// listen URLs had UDP endpoints on all three ports and TCP listeners only on the syslog and dns ports. The next paragraph of the same page contradicts it by naming coap, coaps and dns as UDP schemes.

Reproduction, from the finding:

Run from the repository root:

```powershell
Select-String -Path Application/Surl.Cli.Help.UnitLibrary/AiHelpProse/AiHelpProse.ListenUrls.cs,Application/Surl.Cli.Help.UnitLibrary/ManualText/ManualText.ListenUrls.cs -Pattern 'every other scheme on TCP' | ForEach-Object { "$($_.Filename):$($_.LineNumber)" }; Select-String -Path Protocols/*/Surl.Extended.Protocol.*.UnitLibrary/*Server.cs -Pattern 'class \w+ : IDatagramProtocolServer' | ForEach-Object { $_.Line.Trim() }
```

- Expected: No such statement while other schemes are served by datagram servers.
- Actual: AiHelpProse.ListenUrls.cs:11 and ManualText.ListenUrls.cs:23 make it; CoapProtocolServer, SecureCoapProtocolServer, DnsUdpProtocolServer, SyslogDatagramProtocolServer and WireGuardProtocolServer are datagram servers.

The finding closes only when a later re-audit by the truthfulness auditor confirms the fix, never because this task reaches Done.

## Acceptance criteria

- [x] The finding's reproduction, run from the repository root, gives the expected result, not the actual one it recorded.
- [x] `dotnet build` and the fast tests (`dotnet test --filter "TestCategory!=Integration"`) pass.

## Notes

- The listen-urls topic and the manual now name the UDP-only schemes, the ones on both, `mcp+stdio` (no port) and the rest on TCP. The manual and its pinned test in `ManualTextTests.ListenUrls.cs` changed too, beyond `touches`, because the reproduction reads the manual.
- The build and the fast suite (43154 passed, 13 skipped, 109 projects) were green and format clean.
- Follow-up filed: BL-3269 (stream endpoint refusals for UDP schemes).

## Log

- 2027-01-01: Created.
- 2027-01-01: Backlog -> Doing.
- 2027-01-01: Doing -> Done. listen-urls and the manual name every scheme that listens on UDP; AF-0023's reproduction finds no match
