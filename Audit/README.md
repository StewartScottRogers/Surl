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

| The planted-defect catalogue, base64-encoded so that a search does not return it, and the script that decodes it | [PlantedDefects/](PlantedDefects/) |
| The seeder that plants those defects in an audit's throwaway worktree and writes the manifest of them | `.claude/agents/audit-seeder.md` |

No audit has run and there is no finding. Nothing yet starts the seeder or the auditors: the skill that runs an audit is not built.

## Planted defects

Before an audit, `audit-seeder` plants at least one known defect per auditor in the audit's detached worktree. It
commits nothing: the plants stay uncommitted, hidden from `git status` by `git update-index --assume-unchanged`, and
whoever made the worktree removes it by name afterwards. `Write-AuditFindings.ps1 -PlantedManifest` then files no
finding of a planted defect, states each auditor's caught of planted in the scorecard, and treats an auditor that
missed one, or wrote no reply, as unreliable. Two limits: a second worktree made from HEAD (the quality auditor's
mutation step) does not hold the plants, and a planted defect reported in words that match neither its file nor its
catch fragment is filed as a real finding.

**Auditors must never read `PlantedDefects/`.**

## Not yet built

None of the following exists yet. Each is what ADR-0243 decides it will be.

| What | Where it goes |
| --- | --- |
| The skill that runs an audit | `.claude/skills/audit-office/` |
| Scorecards, one per audit | `Audit/Scorecards/` on the `audit` branch only |

## Branches

The rules and tools of the office are on `factory/phase-1` and reach `master` with its
usual merge. Findings (`Audit/Findings/AF-*.md`) and scorecards are committed to the
`audit` branch only. That branch is never merged into any branch, never deleted and never
force-pushed, and a push to it starts no workflow. Commit to it from a worktree of it
beside the checkout, not inside it.

A lane changes this folder only when its task's `touches` names it.
