---
id: BL-3256
title: Fix AF-0024: surl --aihelp security accounts for its options with 'the other thirteen' but leaves out 14 options in its own table
priority: Normal
assignee: Claude
pipeline: docs
depends-on: []
touches: [Application/Surl.Cli.Help.UnitLibrary/AiHelpProse/AiHelpProse.Security.cs, README.md]
requirement: none
created: 2027-01-01
completed: 2027-01-01
---
# BL-3256 — Fix AF-0024: surl --aihelp security accounts for its options with 'the other thirteen' but leaves out 14 options in its own table

## Goal

The defect the audit office reported as AF-0024 is fixed: its reproduction no longer reproduces, so a re-audit can close the finding.

## Context

Filed from audit finding AF-0024 (Medium, truthfulness auditor), which Stewart accepted. The finding is `Audit/Findings/AF-0024-surl-aihelp-security-accounts-for-its-options-with-the-other.md` on the `audit` branch.

Location: `Application/Surl.Cli.Help.UnitLibrary/AiHelpProse/AiHelpProse.Security.cs:15`

The About text names seven options that write no warning, describes several more, then says 'The other thirteen, ... loosen a secure default and are for tests only'. The page's own option table also lists 14 options the text never names, among them --odoh-proxy-insecure, --ohttp-relay-insecure, --oauth2-allow-http, --oauth2-allow-plain-pkce, --wireguard-accept-any-peer and the predictable-key seeds. Many of them are marked 'yes, for tests only' in the table. README.md (the paragraph at line 205) has the same gap: it lists 'the others' as seven options.

Reproduction, from the finding:

Run from the repository root:

```powershell
$o = (dotnet run --project Application/Surl.Console -c Release -p:PublishAot=false -- --aihelp security) -join [char]10; $prose = ($o -split '## Options')[0]; [regex]::Matches(($o -split '## Options')[1], '(?m)^\| `(--[\w.-]+)') | ForEach-Object { $_.Groups[1].Value } | Where-Object { -not $prose.Contains($_) }
```

- Expected: No output: every option in the table is accounted for in the text.
- Actual: --dpop-seed, --masque-address, --masque-client-address, --oauth2-allow-http, --oauth2-allow-plain-pkce, --oauth2-seed, --odoh-proxy-insecure, --odoh-seed, --ohttp-relay-insecure, --ohttp-seed, --privacy-pass-seed, --vm-socket, --wireguard-accept-any-peer, --wireguard-seed

The finding closes only when a later re-audit by the truthfulness auditor confirms the fix, never because this task reaches Done.

## Acceptance criteria

- [x] The finding's reproduction, run from the repository root, gives the expected result, not the actual one it recorded.
- [x] `dotnet build` and the fast tests (`dotnet test --filter "TestCategory!=Integration"`) pass.

## Notes

The security page now names all 41 options of its table; the reproduction prints nothing. The README paragraph with the same gap now points to `surl --aihelp security` instead of listing part of the others, so `README.md` was added to `touches`. The reasons for each warning claim were checked against the `Write*LooseningWarning` methods in `Surl.Composition`.

## Log

- 2027-01-01: Created.
- 2027-01-01: Backlog -> Doing.
- 2027-01-01: Doing -> Done. surl --aihelp security accounts for every option in its table (AF-0024)
