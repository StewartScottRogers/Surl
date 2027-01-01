---
id: AF-0021
title: TokenCheckResult describes Malformed and WrongType for token type 2 only, though the type 1 checker returns them too
auditor: truthfulness
severity: Medium
status: accepted
reason: Stewart accepted it on 2027-01-01, on the session's advice.
key: truthfulness:Protocols/Http/Surl.PrivacyPass.UnitLibrary/TokenCheckResult.cs:type-1-token-false-doc-comment
task: BL-3253
tasks: BL-3253
found: 2027-01-01
found-at: c9ba62cb12c41e8bac46b4e9bd8ba702d5790f1c
scorecard: 2027-01-01_0309.md
closed:
closed-how:
closed-by:
---
# AF-0021 - TokenCheckResult describes Malformed and WrongType for token type 2 only, though the type 1 checker returns them too

## Summary

The truthfulness auditor reported this at severity Medium: TokenCheckResult describes Malformed and WrongType for token type 2 only, though the type 1 checker returns them too

## Evidence

Location: `Protocols/Http/Surl.PrivacyPass.UnitLibrary/TokenCheckResult.cs:9`

Malformed is documented as 'The bytes are not a 354-byte token' and WrongType as 'The token_type is not 2'. VoprfTokenChecker.Check returns the same enum for token type 1: Malformed when the bytes are not a type 1 token (146 bytes according to the project's CLAUDE.md) and WrongType when token_type is not VoprfTokenFormat.TokenType, which is 0x0001. For that checker both statements are false: a 354-byte type 2 token is not a well-formed one, and type 2 is the wrong type.

## Reproduction

Run from the repository root:

```powershell
Select-String -Path Protocols/Http/Surl.PrivacyPass.UnitLibrary/TokenCheckResult.cs,Protocols/Http/Surl.PrivacyPass.UnitLibrary/VoprfTokenChecker.cs,Protocols/Http/Surl.PrivacyPass.UnitLibrary/VoprfTokenFormat.cs -Pattern '354-byte|is not 2|TokenCheckResult\.(Malformed|WrongType)|= 146|TokenType =|TokenLength' | ForEach-Object { "$($_.Filename):$($_.LineNumber): $($_.Line.Trim())" }
```

- Expected: The comments cover both token types.
- Actual: TokenCheckResult.cs:9 and :12 name only 354 bytes and type 2; VoprfTokenChecker.cs:33 and :38 return the same members; VoprfTokenFormat.cs:11 sets TokenType = 0x0001.

## Re-audits

## Log

- 2027-01-01: filed proposed.
- 2027-01-01: proposed -> accepted. Stewart accepted it on 2027-01-01, on the session's advice.
