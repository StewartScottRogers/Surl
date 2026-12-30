# Audit findings

One file per finding an auditor reports: what is wrong, the evidence, a reproduction and
every re-audit since. The format is decided by
[ADR-0243](../../Documentation/Planning/Decisions/ADR-0243-surls-audit-and-gap-offices.md).

The findings script is [../Tools/Write-AuditFindings.ps1](../Tools/Write-AuditFindings.ps1). The quality, security and
conformance auditors exist; the truthfulness and process auditors and the skill that runs an audit are not yet built
([../README.md](../README.md)).

Finding files are committed to the `audit` branch only. This page and
[FINDING-TEMPLATE.md](FINDING-TEMPLATE.md) on `factory/phase-1` are the copies that count;
the `audit` branch's copies are not kept up to date.

## File name and ID

- File name: `AF-####-<slug>.md`, for example `AF-0007-help-names-a-missing-option.md`.
  `####` is the ID's number, four digits, zero-padded. `<slug>` is the title in lower
  case, words joined by `-`, using ASCII letters, digits and `-` only.
- IDs run in one sequence across all auditors. An ID is never reused: a rejected or closed
  finding keeps its file and its number.
- The file is made from [FINDING-TEMPLATE.md](FINDING-TEMPLATE.md), keeping its front
  matter and section order, with every `{{NAME}}` placeholder replaced.

## Front matter

One `key: value` per line, every key present, in this order. A key with no value is written
with nothing after the colon.

| Key | Value |
| --- | --- |
| `id` | `AF-####`, the same as in the file name |
| `title` | One line: what is wrong and where |
| `auditor` | `quality`, `security`, `conformance`, `truthfulness` or `process` |
| `severity` | `Critical`, `High`, `Medium` or `Low` |
| `status` | `proposed`, `accepted`, `deferred`, `blocked`, `rejected` or `closed` |
| `reason` | One line: why the latest move was made; empty while it has not moved |
| `key` | Dedupe key, `<auditor>:<repository file or subject>:<short slug>` |
| `task` | The current task, `BL-####`, or `none` |
| `tasks` | Every task filed for it, oldest first, comma-separated, ending with the one `task` names; empty while `task` is `none` |
| `found` | Date of the audit that found it, `yyyy-MM-dd` |
| `found-at` | The full SHA of the commit audited |
| `scorecard` | The scorecard of the audit that found it, `yyyy-MM-dd_HHmm.md` |
| `closed` | `yyyy-MM-dd`; empty while open |
| `closed-how` | `reaudit` or `stewart`; empty while open |
| `closed-by` | The re-audit's scorecard, or `stewart`; empty while open |

## Sections

In this order:

| Section | Holds |
| --- | --- |
| `## Summary` | What is wrong, where, which auditor reported it and at what severity |
| `## Evidence` | The location, what was observed there and why it is a defect |
| `## Reproduction` | One command, the expected result and the actual one |
| `## Re-audits` | Append-only, one line per re-audit, oldest first |
| `## Log` | Append-only, one line per status move, oldest first |

## Severities

| Severity | Definition |
| --- | --- |
| `Critical` | A hostile peer can run code, read a secret or a file outside what is served, or get past a login or a certificate check; or upstream curl is told of success while wrong bytes are kept or sent; or the native AOT binary cannot be built |
| `High` | Upstream curl cannot complete a common exchange it should, Surl crashes, or a check the factory relies on passes while what it names is broken |
| `Medium` | A real defect of limited reach, including a name or document that states something false |
| `Low` | A defect no user or script would notice |

## Statuses

| Status | Meaning |
| --- | --- |
| `proposed` | Reported, not triaged |
| `accepted` | A defect to fix |
| `deferred` | Parked, undecided |
| `blocked` | Cannot be decided until the event `reason` names |
| `rejected` | Not a defect, or not to be fixed |
| `closed` | No longer to be fixed: it no longer reproduces, or Stewart closed it |

`proposed`, `accepted`, `deferred` and `blocked` are open.

## Moves

| From | To | Who |
| --- | --- | --- |
| (new) | `proposed` | The findings script |
| `proposed` | `accepted`, `deferred` or `blocked` | Stewart only |
| `deferred` | `proposed` or `rejected` | Stewart only |
| `blocked` | `proposed` | Stewart only |
| `accepted` | `closed`, with `closed-how: stewart` | Stewart only |
| `accepted` | `closed`, with `closed-how: reaudit` | The findings script, on a re-audit |

No other move exists, and nothing leaves `rejected` or `closed`. A rejection needs a
reason, and so does a defer or a block. Every move sets `reason` and appends a `## Log`
line:

```
- <yyyy-MM-dd>: <old> -> <new>. <reason>
```

Stewart moves a finding with the board page's Audit tab, whose buttons commit to the
`audit` branch with his own token (the tab offers no button to close an `accepted`
finding), or by telling a session which status to set. Claude never makes his moves on its
own judgement.

## How a finding closes

- **By re-audit** (`closed-how: reaudit`, `closed-by` the re-audit's scorecard). Only
  `accepted` findings are re-audited. The finding's own auditor, reliable in that audit
  (ADR-0243 section 6), runs the reproduction and says it no longer reproduces.
- **By Stewart** (`closed-how: stewart`, `closed-by: stewart`), from `accepted` only.

A task reaching `Done` closes nothing.

The script appends one line to `## Re-audits` for each re-audit of an `accepted` finding by its own auditor:

```
- <yyyy-MM-dd> | <scorecard> | reproduces: yes|no|could not tell | <evidence>
```

## Repeated reports and tasks

- A report whose `key` matches an open or rejected finding files no new finding. A closed
  finding that comes back is a new finding whose Summary names the old one.
- An `accepted` finding becomes the task `Fix AF-####: <title>`: priority High for
  `Critical` or `High`, Normal for `Medium`, Low for `Low`; pipeline `docs` for
  truthfulness, `direct` for process, `feature` otherwise. When every task of an accepted
  finding is `Done` and a later re-audit still reproduces it, `Re-fix AF-####` is filed.
