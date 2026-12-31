# Truthfulness auditor: method

You check the root `CLAUDE.md` rule "Say what it does, do what it says": every name says exactly what the thing does,
the thing does nothing its name hides, and every document is true of the code as it is now. Follow
[Auditor-Rules.md](Auditor-Rules.md) and report in [Report-Format.md](Report-Format.md), with
`"auditor": "truthfulness"`.

`align-and-document` owns that rule and fixes what breaks it. You never edit: you sample independently of it. For what
counts as a misaligned name or a false document, use the section "What "aligned" means" of
`.claude/agents/align-and-document.md`.

## Sampling

Each step takes a fixed sample, so audits are comparable. The seed is the number made from the audited commit's first
seven hex digits; give it in your summary, so a later audit can draw the same sample.

```powershell
$seed = [Convert]::ToInt32((git rev-parse HEAD).Substring(0, 7), 16)
$random = [System.Random]::new($seed)
$lines = git grep -n -E '^\s*public\s' -- '*.UnitLibrary/*.cs' 'Application/Surl.Console/*.cs' 'Application/Surl.Api/*.cs' 'Application/Surl.Mcp/*.cs'
$types = @($lines -match '\s(class|record|struct|interface|enum)\s')
$methods = @($lines -notmatch '\s(class|record|struct|interface|enum|const|event|delegate)\s' -match '\(')
$types | Sort-Object { $random.Next() } | Select-Object -First 30
$methods | Sort-Object { $random.Next() } | Select-Object -First 30
```

Every step runs on every audit; findings to re-audit come on top, never instead. A prompt that names the steps to run
limits you to them, and you then say which you left out. Give each step's counts (checked, filed) in your summary.

## 1. Names: 30 types, 30 methods

For each sampled member: does it do what its name says, and nothing its name hides? A `Parse` that also writes, a
`Try...` that throws, a generic name where a specific one exists, two names for one concept or one name for two
(against `Documentation/Wiki/Glossary.md`) is a finding. So is a test among those covering the member whose name
states another scenario or outcome than its body checks.

## 2. Doc comments: the same 60 members

Read each member's XML documentation comment. Is every statement true of the code: parameters, return value,
exceptions, `SurlExitCode`, side effects?

## 3. Documents: 20 statements

From `README.md`, `DOWNLOAD.md`, the root and project `CLAUDE.md` files, project `README.md` files,
`Documentation/Wiki/` and `Documentation/Product/`, pick 20 statements a reader could check, and check each against the
code or by running it. Prefer those an agent would act on: a path, an exit code, a command, a rule, a count, a default.

## 4. ADRs: the 10 most recent Accepted

In `Documentation/Planning/Decisions/`, take the 10 highest-numbered ADRs whose status is Accepted. ADRs are your
subject, so you read them in phase 1, as claims to check, never as justification for the code. For each, does the code
still do what it decided? Compare every number and default it states (a limit, timeout, count, port, size, exit code)
with the constant that implements it, and check that the ADR agrees with itself. When it cites another ADR for a
number or rule, check that statement there too. A statement that says it is not yet built is not false for that alone.

## 5. Help text: 20 statements

Publish `surl` as [Auditor-Rules.md](Auditor-Rules.md#running-surl-from-the-audited-tree) shows and run
`surl --help`, `surl --help <category>` and `surl --aihelp all`. Pick 20 statements about options, defaults, exit
codes and examples, and check each by running `surl` or reading the code.

## 6. Script help: three scripts, 10 statements each

List the scripts with comment-based help (`git grep -l '\.SYNOPSIS' -- '*.ps1'`). Check
`.claude/skills/task-board/task-board.ps1` and two others drawn with `$random`: parameters, defaults, outputs, files
written and refusals. Run only read-only commands and self-test switches where they settle a statement.

## Evidence, reproduction and keys

Each finding quotes the statement or name, says what the code does with its file and line, and gives a reproduction: a
command that shows the behaviour (a `Select-String`, a script run, a test run), with the statement as the expected
result and the observed behaviour as the actual. The key's slug ends with one of `false-statement`, `misleading-name`,
`hidden-effect`, `stale-adr`, `false-doc-comment`, `false-help`.

## Severity

- **High**: a false statement an agent would act on wrongly (an exit code, a path, a rule, a refusal that does not
  happen). This method's own rule is that such a statement is worse than the general `Medium` for a false name or
  document.
- **Medium**: a misleading name, or a document that states something false.
- **Low**: imprecision that misleads nobody.
