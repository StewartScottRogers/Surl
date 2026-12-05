---
id: BL-2399
title: Cover the control-character check on cookie attribute values in Surl.Cookies
priority: Normal
assignee: Claude
pipeline: feature
depends-on: []
touches: [Foundation/Surl.Cookies.UnitLibrary, Foundation/Surl.Cookies.UnitTests]
requirement: none
created: 2026-12-05
completed: 2026-12-05
---
# BL-2399 — Cover the control-character check on cookie attribute values in Surl.Cookies

## Goal

`Measure-CodeQuality.ps1 -Library Surl.Cookies.UnitLibrary` reports 100% line and 100% branch coverage, up from
100% line and 98.84% branch.

## Context

Coverage audit of `factory/phase-1` at 224e673a3 (2026-12-05, `Measure-CodeQuality.ps1`, fast tests):

| Member | Declared at | Cx | CRAP | Branch % | Partly covered line |
| --- | --- | ---: | ---: | ---: | --- |
| `CookieDefinitionReader.CheckAttribute` | `Foundation/Surl.Cookies.UnitLibrary/CookieDefinitionReader.cs:78` | 8 | 8 | 95 | 95: 5 of 6 |

- Line 95: `return value is not null && value.Any(char.IsControl) ? "... holds a control character" : string.Empty;`.
- `CookieDefinitionReaderTests` already reach a flag with no value (`Secure`, value null), a valued attribute
  without a control character, and one with one (`TryRead_ControlCharacterInAttributeValue_IsRefused`). The sixth
  outcome is most likely the compiler's cached-delegate null check for the method group `char.IsControl`: line 53
  (`value.Any(char.IsControl)` on the cookie value) always runs first and fills the shared cache, so line 95 never
  sees it empty. That outcome no test can reach on purpose.
- Confirm which outcome is missing first (a flag given an empty value, `Secure=`, is the one other input case).
  If it is the delegate cache, the fix is in production code, not an exclusion: one private
  `HoldsControlCharacter(string)` used by both lines, or a loop, so no unreachable compiler branch is left.

## Acceptance criteria

- [x] The Log records which branch outcome of line 95 was missing and how that was established.
- [x] `CheckAttribute` is at 100% branch coverage, and the cookie value and attribute value control-character
      refusals keep their messages (`the cookie value holds a control character`, `the cookie attribute '<key>' holds
      a control character`), shown by named tests.
- [x] No `[ExcludeFromCodeCoverage]` is added; `Surl.Cookies.UnitLibrary` shows 100 / 100 and no method past
      complexity 10.
- [x] `dotnet build` is clean and `dotnet test --filter "TestCategory!=Integration"` is green.

## Notes

- Filed by the coverage audit for `test-writer`.
- Line 95's missing outcome was the compiler's cached-delegate null check for the method group `char.IsControl` (line 53 fills the shared cache first), unreachable by input. Production fix: one private `HoldsControlCharacter` loop used by both lines; tests added for the exact messages and `Secure=`.

## Log

- 2026-12-05: Created.
- 2026-12-05: Backlog -> Doing.
- 2026-12-05: Doing -> Done. CheckAttribute control-character branch reaches 100% via a shared HoldsControlCharacter helper and named tests
