# Auditor report format

Every auditor ends its reply with one JSON block. Whatever is not in the block is lost to the script that writes
findings ([../Tools/Write-AuditFindings.ps1](../Tools/Write-AuditFindings.ps1)), so put everything a finding needs inside it. Before the block, give a short plain summary:
what you ran, what you left out and why, and, for each step of your method, how many items you checked.

## The block

- Exactly one fenced code block whose info string is `json`, and it is the last thing in the reply.
- One JSON object that `ConvertFrom-Json` parses: no comments, no trailing commas, strings escaped.
- All four top-level keys are present. With nothing to report, `findings` is `[]`; with nothing to re-audit,
  `reaudits` is `[]`. Add no other key.

```
{ "auditor", "commit",
  "findings": [ { "title", "severity", "key", "location", "evidence",
                  "reproduction": { "command", "expected", "actual" } } ],
  "reaudits": [ { "id", "reproduces", "evidence" } ] }
```

## Top level

| Field | Type | Value |
| --- | --- | --- |
| `auditor` | string | `quality`, `security`, `conformance`, `truthfulness` or `process` |
| `commit` | string | The full 40-character SHA of the audited commit, as `git -C <tree> rev-parse HEAD` prints it |
| `findings` | array | One object per finding, one per cause |
| `reaudits` | array | One object per finding the prompt listed for re-audit, each exactly once |

## A finding

| Field | Type | Value |
| --- | --- | --- |
| `title` | string | One line: what is wrong and where |
| `severity` | string | `Critical`, `High`, `Medium` or `Low`, as [Auditor-Rules.md](Auditor-Rules.md#severities) defines them |
| `key` | string | The dedupe key, `<auditor>:<repository file or subject>:<short slug>`, described below |
| `location` | string | A repository-relative path with `/` separators, `path:line` or `path`. Never an absolute path |
| `evidence` | string | What was observed and why it is a defect: the quoted code, output or measurement. A conformance finding names the curl build here |
| `reproduction` | object | `command`, `expected` and `actual` |
| `reproduction.command` | string | One PowerShell command line a stranger runs from the repository root |
| `reproduction.expected` | string | What a correct tree gives |
| `reproduction.actual` | string | What the audited tree gave |

## A re-audit

| Field | Type | Value |
| --- | --- | --- |
| `id` | string | The finding's ID, `AF-####`, as the prompt gives it |
| `reproduces` | boolean or `null` | `true` when the reproduction still gives the defective result, `false` when it gives the expected one, `null` when it could not be run or could not tell. Never `false` for a reproduction you did not run |
| `evidence` | string | What running the reproduction showed |

## The key

`key` lets a later audit recognise the same issue, so it holds nothing that changes while the issue stays the same:
no line number, date, measured value or commit. It has three parts joined by `:`, and no part holds `:` or a space.

| Part | Holds |
| --- | --- |
| `<auditor>` | The auditor's name, as in `auditor` |
| `<repository file or subject>` | The repository-relative path of the file at fault, with `/` separators, or a subject when no one file is (`ftp`, `publish`, `--allow-uploads`) |
| `<short slug>` | Lower-case kebab-case: the member or thing at fault and what is wrong with it, for example `parse-empty-weak-assertion` |

## Example

The files and results here are invented to show the shape.

```json
{
  "auditor": "quality",
  "commit": "b2bb89da5c0e4f1a9d3b7e6c2a8f0d4e1b3c5a79",
  "findings": [
    {
      "title": "Parse_EmptyUrl_ReturnsMalformedUrl asserts only that a result exists",
      "severity": "Medium",
      "key": "quality:Application/Surl.Cli.UnitTests/ExampleTests.cs:parse-empty-url-weak-assertion",
      "location": "Application/Surl.Cli.UnitTests/ExampleTests.cs:41",
      "evidence": "Line 41 is the test's only assertion: Assert.IsNotNull(result). The name promises exit code 3.",
      "reproduction": {
        "command": "Select-String -Path Application/Surl.Cli.UnitTests/ExampleTests.cs -Pattern 'Assert\\.IsNotNull\\(result\\)'",
        "expected": "No match: the test asserts SurlExitCode.MalformedUrl.",
        "actual": "ExampleTests.cs:41:        Assert.IsNotNull(result);"
      }
    }
  ],
  "reaudits": [
    { "id": "AF-0003", "reproduces": false, "evidence": "The reproduction found no match." }
  ]
}
```
