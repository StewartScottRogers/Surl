---
id: BL-3253
title: Fix AF-0021: TokenCheckResult describes Malformed and WrongType for token type 2 only, though the type 1 checker returns them too
priority: Normal
assignee: Claude
pipeline: docs
depends-on: []
touches: [Protocols/Http/Surl.PrivacyPass.UnitLibrary/TokenCheckResult.cs]
requirement: none
created: 2027-01-01
completed: 2027-01-01
---
# BL-3253 — Fix AF-0021: TokenCheckResult describes Malformed and WrongType for token type 2 only, though the type 1 checker returns them too

## Goal

The defect the audit office reported as AF-0021 is fixed: its reproduction no longer reproduces, so a re-audit can close the finding.

## Context

Filed from audit finding AF-0021 (Medium, truthfulness auditor), which Stewart accepted. The finding is `Audit/Findings/AF-0021-tokencheckresult-describes-malformed-and-wrongtype-for-token.md` on the `audit` branch.

Location: `Protocols/Http/Surl.PrivacyPass.UnitLibrary/TokenCheckResult.cs:9`

Malformed is documented as 'The bytes are not a 354-byte token' and WrongType as 'The token_type is not 2'. VoprfTokenChecker.Check returns the same enum for token type 1: Malformed when the bytes are not a type 1 token (146 bytes according to the project's CLAUDE.md) and WrongType when token_type is not VoprfTokenFormat.TokenType, which is 0x0001. For that checker both statements are false: a 354-byte type 2 token is not a well-formed one, and type 2 is the wrong type.

Reproduction, from the finding:

Run from the repository root:

```powershell
Select-String -Path Protocols/Http/Surl.PrivacyPass.UnitLibrary/TokenCheckResult.cs,Protocols/Http/Surl.PrivacyPass.UnitLibrary/VoprfTokenChecker.cs,Protocols/Http/Surl.PrivacyPass.UnitLibrary/VoprfTokenFormat.cs -Pattern '354-byte|is not 2|TokenCheckResult\.(Malformed|WrongType)|= 146|TokenType =|TokenLength' | ForEach-Object { "$($_.Filename):$($_.LineNumber): $($_.Line.Trim())" }
```

- Expected: The comments cover both token types.
- Actual: TokenCheckResult.cs:9 and :12 name only 354 bytes and type 2; VoprfTokenChecker.cs:33 and :38 return the same members; VoprfTokenFormat.cs:11 sets TokenType = 0x0001.

The finding closes only when a later re-audit by the truthfulness auditor confirms the fix, never because this task reaches Done.

## Acceptance criteria

- [x] The finding's reproduction, run from the repository root, gives the expected result, not the actual one it recorded.
- [x] `dotnet build` and the fast tests (`dotnet test --filter "TestCategory!=Integration"`) pass.

## Notes

Surl Lane Software Engineer: reworded the two doc comments in `TokenCheckResult.cs` to cover both token types. The reproduction no longer matches `354-byte` or `is not 2`. Clean `-warnaserror` build; fast tests 43154 passed, 0 failed, 13 skipped; format clean. The finding file was not on `origin/audit`, so the reproduction copied into this task was used.

## Log

- 2027-01-01: Created.
- 2027-01-01: Backlog -> Doing.
- 2027-01-01: Doing -> Done. TokenCheckResult's Malformed and WrongType comments now cover both token types
