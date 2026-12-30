# Audit

The audit office: independent AI auditors that judge Surl's code and process, decided by
[ADR-0243](../Documentation/Planning/Decisions/ADR-0243-surls-audit-and-gap-offices.md).
This folder is a shared project, `Audit.shproj`, in `Surl.slnx`.

## What exists now

| What | Where |
| --- | --- |
| The finding format | [Findings/README.md](Findings/README.md) |
| The finding template | [Findings/FINDING-TEMPLATE.md](Findings/FINDING-TEMPLATE.md) |
| Triage of accepted findings into tasks | [Triage.md](Triage.md) |
| The script that writes findings and a scorecard from the auditors' replies and closes findings on re-audit, the script that files their tasks, and their self-tests | [Tools/](Tools/) |
| The `audit` branch on `origin`, where findings and scorecards are to be kept | branch `audit`; it holds no finding yet |
| The rules every auditor follows | [Instructions/Auditor-Rules.md](Instructions/Auditor-Rules.md) |
| The report block an auditor ends with | [Instructions/Report-Format.md](Instructions/Report-Format.md) |
| The quality, security, conformance, truthfulness and process methods | [Instructions/Quality.md](Instructions/Quality.md), [Instructions/Security.md](Instructions/Security.md), [Instructions/Conformance.md](Instructions/Conformance.md), [Instructions/Truthfulness.md](Instructions/Truthfulness.md), [Instructions/Process.md](Instructions/Process.md) |
| The quality, security, conformance, truthfulness and process auditors | `.claude/agents/audit-quality.md`, `audit-security.md`, `audit-conformance.md`, `audit-truthfulness.md`, `audit-process.md` |

No audit has run and there is no finding. Nothing yet starts these auditors: the skill that runs an audit is not built.

## Not yet built

None of the following exists yet. Each is what ADR-0243 decides it will be.

| What | Where it goes |
| --- | --- |
| The `audit-seeder` agent | `.claude/agents/audit-seeder.md` |
| The skill that runs an audit | `.claude/skills/audit-office/` |
| The planted-defect catalogue | `Audit/PlantedDefects/` |
| Scorecards, one per audit | `Audit/Scorecards/` on the `audit` branch only |

## Branches

The rules and tools of the office are on `factory/phase-1` and reach `master` with its
usual merge. Findings (`Audit/Findings/AF-*.md`) and scorecards are committed to the
`audit` branch only. That branch is never merged into any branch, never deleted and never
force-pushed, and a push to it starts no workflow. Commit to it from a worktree of it
beside the checkout, not inside it.

A lane changes this folder only when its task's `touches` names it.
