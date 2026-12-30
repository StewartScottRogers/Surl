# Audit

The audit office: independent AI auditors that judge Surl's code and process, decided by
[ADR-0243](../Documentation/Planning/Decisions/ADR-0243-surls-audit-and-gap-offices.md).
This folder is a shared project, `Audit.shproj`, in `Surl.slnx`.

An audit is run with the `audit-office` skill, [.claude/skills/audit-office/SKILL.md](../.claude/skills/audit-office/SKILL.md),
by the session Stewart talks to, never by a lane or other subagent. No audit has run and there is no finding.

## Every file here

| File | What it is |
| --- | --- |
| `README.md` | This map and the office's limits |
| `Audit.shproj`, `Audit.projitems` | The shared project that shows the folder in the solution |
| [Triage.md](Triage.md) | How accepted findings become tasks |
| [Findings/README.md](Findings/README.md) | The finding format, severities, statuses and moves |
| [Findings/FINDING-TEMPLATE.md](Findings/FINDING-TEMPLATE.md) | The template a finding file is made from |
| [Instructions/Auditor-Rules.md](Instructions/Auditor-Rules.md) | The rules every auditor follows |
| [Instructions/Report-Format.md](Instructions/Report-Format.md) | The report block an auditor ends with |
| [Instructions/Quality.md](Instructions/Quality.md) | The quality auditor's method |
| [Instructions/Security.md](Instructions/Security.md) | The security auditor's method |
| [Instructions/Conformance.md](Instructions/Conformance.md) | The conformance auditor's method |
| [Instructions/Truthfulness.md](Instructions/Truthfulness.md) | The truthfulness auditor's method |
| [Instructions/Process.md](Instructions/Process.md) | The process auditor's method |
| [PlantedDefects/Catalogue.md.b64](PlantedDefects/Catalogue.md.b64) | The planted-defect catalogue, base64-encoded so that a search does not return it |
| [PlantedDefects/Read-PlantedCatalogue.ps1](PlantedDefects/Read-PlantedCatalogue.ps1) | Decodes the catalogue for the seeder, and encodes an edited one |
| [Tools/Write-AuditFindings.ps1](Tools/Write-AuditFindings.ps1) | Writes findings and a scorecard from the auditors' replies and records re-audits |
| [Tools/Test-WriteAuditFindings.ps1](Tools/Test-WriteAuditFindings.ps1) | Self-test of that script |
| [Tools/New-TasksFromAcceptedFindings.ps1](Tools/New-TasksFromAcceptedFindings.ps1) | Files the tasks of accepted findings |
| [Tools/Test-NewTasksFromAcceptedFindings.ps1](Tools/Test-NewTasksFromAcceptedFindings.ps1) | Self-test of that script |

Outside this folder:

| What | Where |
| --- | --- |
| The skill that runs an audit | `.claude/skills/audit-office/` |
| The five auditors | `.claude/agents/audit-quality.md`, `audit-security.md`, `audit-conformance.md`, `audit-truthfulness.md`, `audit-process.md` |
| The seeder that plants the catalogue's defects in an audit's throwaway worktree and writes their manifest | `.claude/agents/audit-seeder.md` |
| Findings (`Audit/Findings/AF-*.md`) and scorecards (`Audit/Scorecards/`, one per audit) | the `audit` branch on `origin` only; it holds none yet |

## Planted defects

Before an audit, `audit-seeder` plants at least one known defect per auditor in the audit's detached worktree. It
commits nothing: the plants stay uncommitted, hidden from `git status` by `git update-index --assume-unchanged`, and
whoever made the worktree removes it by name afterwards. `Write-AuditFindings.ps1 -PlantedManifest` then files no
finding of a planted defect, states each auditor's caught of planted in the scorecard, and treats an auditor that
missed one, or wrote no reply, as unreliable. Two limits: a second worktree made from HEAD (the quality auditor's
mutation step) does not hold the plants, and a planted defect reported in words that match neither its file nor its
catch fragment is filed as a real finding.

**Auditors must never read `PlantedDefects/`.**

## Branches

The rules and tools of the office are on `factory/phase-1` and reach `master` with its
usual merge. Findings (`Audit/Findings/AF-*.md`) and scorecards are committed to the
`audit` branch only. That branch is never merged into any branch, never deleted and never
force-pushed, and a push to it starts no workflow. Commit to it from a worktree of it
beside the checkout, not inside it.

A lane changes this folder only when its task's `touches` names it.
