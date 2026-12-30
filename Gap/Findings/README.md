# Gap findings

One file per cause of a measured gap, `GF-####-<slug>.md`, numbered in one sequence; an ID is never reused
([ADR-0243](../../Documentation/Planning/Decisions/ADR-0243-surls-audit-and-gap-offices.md), section 4).
[`../Tools/Write-GapFindings.ps1`](../Tools/Write-GapFindings.ps1) writes them from the measurements.

A gap is a measurement, not a claim awaiting triage: a finding is filed `open` at once.

## Format

[`FINDING-TEMPLATE.md`](FINDING-TEMPLATE.md). Front matter is one `key: value` per line, in this order.

| Key | Value |
| --- | --- |
| `id` | `GF-####` |
| `title` | One line naming the cause |
| `area` | `behaviour` or `protocols` |
| `severity` | `Critical`, `High`, `Medium` or `Low`; `Medium` without an analyst's report |
| `status` | `open`, `closed` or `rejected` |
| `reason` | One line: why the latest move was made; empty while it has not moved |
| `platforms` | Platform names, comma-separated |
| `items` | Comma-separated. `behaviour`: skip reasons of the pass-rate file, or `failed`. `protocols`: URL schemes |
| `key` | Dedupe key, `<area>:<slug>` |
| `task` | The current task, `BL-####`, or `none` |
| `tasks` | Every task filed for it, oldest first, comma-separated; empty while `task` is `none` |
| `found` | `yyyy-MM-dd` |
| `found-at` | The full SHA of the commit the finding was filed at |
| `regression` | `true` once a closed finding has reopened, else `false` |
| `closed` | `yyyy-MM-dd`; empty while not closed |

Sections, in order: `## Summary`, `## Evidence`, `## Suggestion`, `## Measurements` and `## Log`, the last two
append-only. A `Measurements` line is added only when what is measured differs from the line before it.

## Statuses and closing

| From | To | Who |
| --- | --- | --- |
| (new) | `open` | The findings script |
| `open` | `closed` | The findings script, when a measurement shows every item on each of its platforms `match`, or `excluded` with a reason |
| `closed` | `open`, `regression: true` | The findings script, when an item measures `gap` or `unmeasured` again |
| `open` | `rejected` | Stewart only, with a `reason` |

A finding never closes because its task reached `Done`. A platform or item that was not measured closes nothing. The
script changes nothing in a `rejected` finding but its `Measurements`, and files nothing new for its items.
