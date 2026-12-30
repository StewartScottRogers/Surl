# ADR-0243 — Surl's audit and gap offices, and what their board tabs show

Status: Accepted
Date: 2026-12-30
Decided by Claude under Stewart's delegation.

Nothing here is built when this is decided. It is what BL-3141 to BL-3163 build.

## Context

Stewart asked on 2026-12-30: "Make sure the Surl task board has an Audit tab and a Gaps tab like those on Curl".
The Curl port's board page has Tasks, Audit and Gaps tabs, fed by two offices: an audit office of independent AI
auditors, and a gap analysis office that measures the port against upstream curl. Its ADRs are not Surl decisions
and its findings and scores are never evidence here ([ADR-0003](ADR-0003-upstream-curl-is-surls-only-oracle.md));
its code and its shape may be copied.

Surl differs from the port in ways that decide the answers below: it has no dark factory shifts, herdr tabs or
`claude -p` lanes (lanes are subagents, and the coordinator is the session Stewart talks to; root `CLAUDE.md`,
"Dark factory"), and Stewart's approval is needed for merges the port's `audit` and `gap` pull requests would make.

## Decision

### 1. Where each office's files live

| Path | Branch | Holds |
| --- | --- | --- |
| `Audit/README.md`, `Audit/Triage.md`, `Audit/Instructions/`, `Audit/Tools/`, `Audit/PlantedDefects/` | `factory/phase-1` | The audit office's rules, methods, scripts and planted-defect catalogue |
| `Audit/Findings/README.md`, `Audit/Findings/FINDING-TEMPLATE.md` | `factory/phase-1` | The finding format. These copies are the ones that count; the `audit` branch's copies are not kept up to date |
| `Audit/Findings/AF-####-<slug>.md`, `Audit/Scorecards/` | `audit` only | Findings and one scorecard per audit, `yyyy-MM-dd_HHmm.md` |
| `.claude/agents/audit-*.md`, `.claude/skills/audit-office/` | `factory/phase-1` | The auditor and seeder agents and the skill that runs them |
| `Gap/` (all of it: `Instructions/`, `Tools/`, `Baselines/`, `Measurements/`, `Findings/`, `Scorecards/`, `Triage.md`, `RunGapAnalysis.ps1`) | `factory/phase-1` | The whole gap office, findings included. There is no `gap` branch |
| `.claude/agents/gap-*.md`, `.claude/skills/gap-office/` | `factory/phase-1` | The gap analysts and their skill |

`Audit/` and `Gap/` are shared projects in `Surl.slnx`, as `Tasks/` is, and reach `master` with the usual merge of
`factory/phase-1`.

The `audit` branch is created once, from `factory/phase-1`, and is **never merged into any branch** and never
deleted. It is committed to and pushed like a feature branch, without force, so the git rules need no new exception.
Findings are kept off `factory/phase-1` so that a lane's checkout does not hold them and a change to one does not
start a merge. Scripts that read or write findings take the folder of a worktree of `audit` as a parameter. A
worktree an office makes sits beside the checkout, not inside it, and is removed by name afterwards.

A push to `audit` must start no workflow: `ci.yml` and `gource.yml` ignore that branch, and they do so in the commit
the branch is created from, since GitHub reads a push's workflows from the pushed commit.

### 2. Audit findings

One file per finding, `AF-####-<slug>.md`, numbered in one sequence; an ID is never reused. Front matter, one
`key: value` per line, in this order:

| Key | Value |
| --- | --- |
| `id` | `AF-####` |
| `title` | One line: what is wrong and where |
| `auditor` | `quality`, `security`, `conformance`, `truthfulness` or `process` |
| `severity` | `Critical`, `High`, `Medium` or `Low` |
| `status` | One of the six below |
| `reason` | One line: why the latest move was made; empty while it has not moved |
| `key` | Dedupe key, `<auditor>:<repository file or subject>:<short slug>` |
| `task` | The current task, `BL-####`, or `none` |
| `tasks` | Every task filed for it, oldest first, comma-separated, ending with the one `task` names; empty while `task` is `none` |
| `found` | `yyyy-MM-dd` |
| `found-at` | The full SHA of the commit audited |
| `scorecard` | The scorecard of the audit that found it |
| `closed` | `yyyy-MM-dd`; empty while open |
| `closed-how` | `reaudit` or `stewart`; empty while open |
| `closed-by` | The re-audit's scorecard, or `stewart`; empty while open |

Sections, in order: `## Summary`, `## Evidence`, `## Reproduction` (one command, the expected result and the actual
one), `## Re-audits` and `## Log`, the last two append-only.

Severities: **Critical**, a hostile peer can run code, read a secret or a file outside what is served, or get past a
login or a certificate check; or upstream curl is told of success while wrong bytes are kept or sent; or the native
AOT binary cannot be built. **High**, upstream curl cannot complete a common exchange it should, Surl crashes, or a
check the factory relies on passes while what it names is broken. **Medium**, a real defect of limited reach,
including a name or document that states something false. **Low**, a defect no user or script would notice.

Statuses: `proposed` (reported, not triaged), `accepted` (a defect to fix), `deferred` (parked, undecided),
`blocked` (cannot be decided until `reason`'s event), `rejected` (not a defect, or not to be fixed) and `closed`.
The first four are open.

| From | To | Who |
| --- | --- | --- |
| (new) | `proposed` | The findings script |
| `proposed` | `accepted`, `deferred` or `blocked` | Stewart only |
| `deferred` | `proposed` or `rejected` | Stewart only |
| `blocked` | `proposed` | Stewart only |
| `accepted` | `closed`, `closed-how: stewart` | Stewart only |
| `accepted` | `closed`, `closed-how: reaudit` | The findings script, on a re-audit |

No other move exists, and nothing leaves `rejected` or `closed`. A rejection needs a reason, and so does a defer or
a block. Every move sets `reason` and appends a `## Log` line, `- <date>: <old> -> <new>. <reason>`. Stewart moves a
finding with the Audit tab's buttons, which commit with his own token, or by telling a session which to set; Claude
never makes his moves on its own judgement. **No standing accept is carried over from the Curl port.**

A finding closes by re-audit only when its own auditor, reliable in that audit (section 6), runs the reproduction
and says it no longer reproduces. A task reaching `Done` closes nothing. Only `accepted` findings are re-audited. A
report whose `key` matches an open or rejected finding files nothing new; a closed one that comes back is a new
finding that names the old one.

`accepted` findings become tasks by the Audit tab's release button (the `release-approved-findings.yml` workflow) or
the script it runs: `Fix AF-####: <title>`, priority High for Critical or High, Normal for Medium, Low for Low;
pipeline `docs` for truthfulness, `direct` for process, `feature` otherwise. When every task of an accepted finding
is `Done` and a later re-audit still reproduces it, the script files `Re-fix AF-####`.

### 3. Who runs an office

The session Stewart talks to (the coordinator) runs both offices, from their skills, starting auditors, the seeder
and analysts with the Agent tool. There is no `RunAudit` script, herdr tab or `claude -p` process. A lane or any
other subagent never runs an office, and no auditor or analyst starts subagents. Office subagents count against the
limits of nine subagents and 64 GB.

An audit is due when Stewart asks, before a release, and when accepted findings have all their tasks `Done` with no
re-audit since. A gap analysis is due when Stewart asks, before a release, and when a pinned build or a pass-rate
row changes. Neither is scheduled, and neither blocks a merge or a release.

The auditors are `audit-quality`, `audit-security`, `audit-conformance`, `audit-truthfulness` and `audit-process`,
with `audit-seeder`; quality, conformance and truthfulness run on Opus, the rest on Sonnet, as the port's do. Each
auditor has `tools: Read, Grep, Glob, Bash`, never edits, judges a detached worktree of one commit, reads neither
findings, scorecards, the catalogue nor another's report, gives evidence and a reproduction for every finding, and
ends with one JSON block: `auditor`, `commit`, `findings` (each `title`, `severity`, `key`, `location`, `evidence`
and `reproduction` with `command`, `expected`, `actual`) and `reaudits` (each `id`, `reproduces` as `true`, `false`
or `null` for could not tell, and `evidence`). Conformance means the pinned upstream curl completes the exchange
against surl; no auditor uses the Curl port, and no audit compares speed or size with curl.

### 4. Gap areas and scoring

Two areas are measured first. More are added later as new names under `areas`, without a schema change.

| Area | Items | `match` | `gap` | `unmeasured` | `excluded` |
| --- | --- | --- | --- | --- | --- |
| `behaviour` | Upstream's test cases, per platform, from the "Current" table of [Upstream-Test-Case-Pass-Rate.md](../../Conformance/Upstream-Test-Case-Pass-Rate.md) | Passed | Failed | Skipped less test-server-choice | test-server-choice |
| `protocols` | The union of the `protocols` fields of the `curl`-kind builds in `UpstreamCurlBuilds.json`, the same list on every platform | `surl` reports listening on `<scheme>://127.0.0.1:0` | It refuses, or never reports listening | It could not be tried, with the reason | A scheme no server answers (`file`, `ipfs`, `ipns`), each with its reason in `Gap/Baselines/scheme-exclusions.json` |

A `protocols` match says Surl listens for the scheme, not that it behaves; the page and `Gap/README.md` say so.
Skips stay `unmeasured`, whatever their reason, except test-server-choice: moving a reason to `excluded` is a later
decision recorded in an ADR, never a quiet change in the exporter.

The score is `match` out of `match + gap + unmeasured`. An excluded item counts in neither. A platform's score sums
the four counts over the areas measured on it, and the headline is the lowest platform's score, with the areas it
covers named. A platform or area with no measurement is shown as not measured, never as zero and never filled in.

A measurement is kept in `Gap/Measurements/protocols.json`: `platforms`, keyed by platform, each with `commit`,
`date` and `items` (`item`, `state`, `reason`, and for a `gap` `exitCode` and `message`). `Gap/Scorecards/history.json`
is an array of `history` entries as below, one per platform and stamp.

Gap findings are `Gap/Findings/GF-####-<slug>.md`, one per cause, with front matter `id`, `title`, `area`,
`severity`, `status`, `reason`, `platforms`, `items`, `key`, `task`, `tasks`, `found`, `found-at`, `regression`,
`closed`. Their statuses are `open`, `closed` and `rejected`. A gap is a measurement, not a claim awaiting triage:
the script files `open`, and `Close GF-####` tasks are filed for it without asking. **Only Stewart sets
`rejected`** (with a reason). A finding closes only when a later measurement shows every item on each of its
platforms `match`, or `excluded` with a reason; it reopens with `regression: true` when one fails again, and
`Re-close GF-####` is filed when all its tasks are `Done` and it still measures open. Analysts end with one JSON
block: `area` and `causes`, each `title`, `severity`, `platforms`, `items`, `evidence` and `suggestion`. Without a
report a cause is one area and reason, severity `Medium`.

### 5. `data.json`, schema 1

Published to the `gource` branch as `gaps/data.json` by `gource.yml` from `factory/phase-1`; not committed there.
The page shows a message, and no numbers, for a `schema` other than 1. Counts are `match`, `gap`, `unmeasured` and
`excluded`, all whole numbers; percentages are computed by the page.

| Field | Value |
| --- | --- |
| `schema` | `1` |
| `generated` | UTC time written, ISO 8601 |
| `release` | The upstream curl release, from `UpstreamCurlBuilds.json` |
| `lowest` | `null` when nothing is measured, else `platform`, the four counts summed over its measured areas, and `areas`, their names; a tie takes the first in the pass-rate table's order |
| `areas` | Object keyed by area name; each has `platforms`, keyed by platform name |
| `areas.<area>.platforms.<platform>` | `null` when not measured, else the four counts, `commit` and `date` (`yyyy-MM-dd`) of the measurement |
| `history` | Array, oldest first: `stamp` (`yyyy-MM-dd_HHmm`), `platform`, `commit` (the one the run was made at), `areas` (area name to the four counts) |
| `open` | Array of open gap findings: `id`, `title`, `area`, `severity`, `platforms`, `items` (strings), `task` (`BL-####` or `null`), `regression` (`true` or `false`) |

`history` and `open` are empty arrays until a run fills them.

### 6. Independence, and what is not guarded

What keeps an audit independent of the work it judges:

- Auditors are fresh agents, never forks, given only the commit, their instructions and the findings to re-audit.
- They did not write the code, and they judge a detached worktree of it.
- Findings and scorecards are on a branch no lane checks out.
- `audit-seeder` plants known defects from an encoded catalogue into the audited worktree before each audit. An
  auditor that misses one planted for it, returns no report or changes the tree is unreliable for that audit: its
  re-audits close nothing.

**No change is made to `.claude/settings.json` or the hooks**, and there is no CI guard or branch protection for
either office. So, stated plainly:

- A lane can read and change `Audit/`, `Gap/` and the auditor and analyst agents, the planted-defect catalogue
  included: encoding hides it from a search, not from a reader. Lanes build these files.
- Any session with push rights can change a finding on `audit`, or set a status only Stewart may set. Only the rule
  and the git history stand against that.
- The session that runs an audit is the one that coordinated the work audited, and writes the auditors' prompts.
- A lane can change a gap tool, a baseline or an exclusion and so move the score. Review and history show it;
  nothing prevents it.

A lane changes `Audit/`, `Gap/` or an office agent only when its task's `touches` names it.

### 7. The board tabs

The board page (`.github/board/site/index.html`) has three tabs, `#tasks` (the default, the page as it is),
`#audit` and `#gaps`.

- **Audit** reads the findings on the `audit` branch: columns Waiting for you, Approved, Fixed awaiting re-audit
  (an `accepted` finding whose every task is `Done`), Deferred and Blocked, and folds Rejected and Closed. With a
  saved token it offers Stewart's moves of section 2 (all but his close of an accepted finding, which he tells a
  session) and releases approved findings as tasks. With no findings or no branch it says so, with no error.
- **Gaps** frames the dashboard at `../gaps/`, which says "No gap analysis has been published yet." when there is
  no `data.json`, and otherwise shows the headline, each area per platform with its four counts, the trend and the
  open findings. It labels the coverage report as Surl's quality gates, not a comparison with curl.

The board page and the Curl port's are on one origin, `stewartscottrogers.github.io`, so they share
`localStorage`. Surl's keys are `surl-board-github-token` and `surl-board-github-token-saved-at`, never the port's.
The token is for the Surl repository only, with Contents read and write, and Actions read and write for the release
button. Sharing an origin means a script on either page could read the other's token; the separate keys prevent
accidents, not that.

## Consequences

- Both tabs can be true from the day they are published: they say that nothing has run.
- The first `behaviour` scores will be far below the 100.0% pass rate, because skipped cases count against them
  (on `win-x64`, 1,205 of 1,979 by the row of commit `1ffe549f`). The pass rate is unchanged and means what it did.
- Some skips, such as upstream's unit tests, can never be passed, so `behaviour` cannot reach 100% until a later
  ADR excludes them.
- A platform with fewer measured areas is compared with one that has more; `lowest.areas` says which were counted.
- Independence is weaker than the port's, whose lanes are kept out by a hook and CI. Adding such a guard is a later
  decision, since it changes `.claude/settings.json`.

## Alternatives considered

- **Pull requests from `audit` to `master`, as the port does.** It needs a new standing exception to merge, and puts
  findings in the checkout lanes work in.
- **Findings on `factory/phase-1`.** Simpler for scripts, but each of Stewart's moves would be a commit among the
  lanes' pushes, and auditors would have the findings in the tree they judge.
- **Excluding every skip that can never be passed now.** A better-looking score decided by the party being scored.
