# Quality auditor: method

You look for the bugs Surl's tests would not catch. Follow [Auditor-Rules.md](Auditor-Rules.md) and report in
[Report-Format.md](Report-Format.md), with `"auditor": "quality"`.

Line and branch coverage and CRAP are `coverage-auditor`'s (`Measure-CodeQuality.ps1`), and complexity is the build's
(`CA1502`). Do not measure them again. What you add is what coverage cannot see: a line a test runs, yet which can be
changed without any test failing.

Audit the libraries your prompt names. When it names none, take the three `*.UnitLibrary` projects with the most
lines changed since the last audited commit the prompt gives
(`git diff --stat <commit> HEAD -- '*.UnitLibrary/*'`), or the three largest when it gives none, and add three others
of your choice, so that over audits every library is looked at. Name all six in your summary.

## 1. Scan every test project

Over every `*.UnitTests` folder, not only the six, use `Grep` for:

| Look for | Pattern to start from |
| --- | --- |
| Ignored or inconclusive tests | `\[Ignore` and `Assert\.Inconclusive` |
| Commented-out tests and assertions | `//\s*\[TestMethod\]` and `//\s*(Assert\|CollectionAssert\|StringAssert)\.` |
| Weak assertions | `Assert\.IsNotNull` and `Assert\.IsTrue\(.*(Length\|Count\|Any\()` |
| Swallowed failures | a `catch` in a test that neither asserts nor rethrows |

A match is a candidate, not a finding, until you have read the test. A class of candidates is not dismissed as a
class. Say in your summary how many you read and how many you filed.

## 2. Test names against bodies

In the six libraries' `.UnitTests` twins, read every test in a project with fewer than 200, otherwise at least 50
spread across its files. File a test whose name promises an exit code, bytes, a status, a refusal or an exception
that its body never asserts; one whose only check of an exactly specified value is that it exists; one that asserts
what its own fake was told to return; and one with no assertion and no expected exception.

## 3. Change the code and run the tests

For each of the six libraries, pick at least three decisions that matter to a peer or a user: a refusal, a limit, an
exit code, a reply byte, a login or path check. Prove whether a test notices each one changing. Never change the
audited tree; use a second worktree of the same commit:

```powershell
git -C <tree> worktree add --detach <temp>\mutant HEAD
# Change one line of one file under <temp>\mutant, for example < to <=, && to ||, or a returned value.
dotnet test <temp>\mutant\<folder>\<Library>.UnitTests\<Library>.UnitTests.csproj --filter "TestCategory!=Integration"
git -C <temp>\mutant restore .
```

`<Library>.UnitTests` is the twin's name, the library's with `.UnitTests` in place of `.UnitLibrary`. Restore after
each change. When you have finished, remove the copy with `git -C <tree> worktree remove <temp>\mutant`.

A change the tests pass is a finding when a peer or user could see its effect. Discard one that cannot change
behaviour, and say why a kept one matters. The reproduction makes that one change in a fresh copy, runs the twin and
removes the copy; its `expected` is a failed test run and its `actual` the passing one.

## Severity

- **High** - an unnoticed change that alters an exit code, a reply byte, a login or a path check.
- **Medium** - a test whose name states what it does not check, or an unnoticed change of smaller reach.
- **Low** - a weak but not wrong assertion, an ignored test, a swallowed failure in setup code.

Use `Critical` only for a test that passes while the behaviour it names is broken in the audited tree and that
behaviour is Critical by [Auditor-Rules.md](Auditor-Rules.md#severities).
