---
id: AF-0024
title: surl --aihelp security accounts for its options with 'the other thirteen' but leaves out 14 options in its own table
auditor: truthfulness
severity: Medium
status: accepted
reason: Stewart accepted it on 2027-01-01, on the session's advice.
key: truthfulness:Application/Surl.Cli.Help.UnitLibrary/AiHelpProse/AiHelpProse.Security.cs:other-thirteen-false-help
task: BL-3256
tasks: BL-3256
found: 2027-01-01
found-at: c9ba62cb12c41e8bac46b4e9bd8ba702d5790f1c
scorecard: 2027-01-01_0309.md
closed:
closed-how:
closed-by:
---
# AF-0024 - surl --aihelp security accounts for its options with 'the other thirteen' but leaves out 14 options in its own table

## Summary

The truthfulness auditor reported this at severity Medium: surl --aihelp security accounts for its options with 'the other thirteen' but leaves out 14 options in its own table

## Evidence

Location: `Application/Surl.Cli.Help.UnitLibrary/AiHelpProse/AiHelpProse.Security.cs:15`

The About text names seven options that write no warning, describes several more, then says 'The other thirteen, ... loosen a secure default and are for tests only'. The page's own option table also lists 14 options the text never names, among them --odoh-proxy-insecure, --ohttp-relay-insecure, --oauth2-allow-http, --oauth2-allow-plain-pkce, --wireguard-accept-any-peer and the predictable-key seeds. Many of them are marked 'yes, for tests only' in the table. README.md (the paragraph at line 205) has the same gap: it lists 'the others' as seven options.

## Reproduction

Run from the repository root:

```powershell
$o = (dotnet run --project Application/Surl.Console -c Release -p:PublishAot=false -- --aihelp security) -join [char]10; $prose = ($o -split '## Options')[0]; [regex]::Matches(($o -split '## Options')[1], '(?m)^\| `(--[\w.-]+)') | ForEach-Object { $_.Groups[1].Value } | Where-Object { -not $prose.Contains($_) }
```

- Expected: No output: every option in the table is accounted for in the text.
- Actual: --dpop-seed, --masque-address, --masque-client-address, --oauth2-allow-http, --oauth2-allow-plain-pkce, --oauth2-seed, --odoh-proxy-insecure, --odoh-seed, --ohttp-relay-insecure, --ohttp-seed, --privacy-pass-seed, --vm-socket, --wireguard-accept-any-peer, --wireguard-seed

## Re-audits

## Log

- 2027-01-01: filed proposed.
- 2027-01-01: proposed -> accepted. Stewart accepted it on 2027-01-01, on the session's advice.
