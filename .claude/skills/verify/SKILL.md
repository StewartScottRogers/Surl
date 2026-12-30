---
name: verify
description: Full pre-commit verification for the Surl solution — restore, build with warnings as errors, format check, and tests. Use before committing, when asked to verify, check, or validate the solution, or at the end of any multi-file change.
---
# Verify the solution

Run in order from the repository root; stop and fix at the first failure.

1. `powershell -NoProfile -ExecutionPolicy Bypass -File .claude/skills/verify/convert-lf-cs-files-to-crlf.ps1`
   — rewrites every `.cs` file that a tool wrote with LF (tracked, or untracked and not ignored) to CRLF, as
   `.editorconfig` asks and a fresh Windows checkout holds it. It runs first so the build, the format check and the
   tests all read the same bytes. `.gitattributes` (`* text=auto`) stores LF either way, so a file whose only change
   was its line endings leaves `git diff` empty: nothing to commit and no task to file.
2. `dotnet restore`
3. `dotnet build --no-restore -warnaserror`
4. `dotnet format --verify-no-changes` — if it fails, run `dotnet format` and report which files changed.
5. `dotnet test --no-build --filter "TestCategory!=Integration"`
6. If the change touched integration-level code (a started process, real DNS, files outside a test's own temp directory; see `.claude/rules/testing.md`), also run `dotnet test --no-build --filter "TestCategory=Integration"`.

Report a short summary: build status, warning count, tests passed/failed/skipped, and files reformatted.

## Integrating a dark factory lane (ADR-0202)
Steps 1 to 5 are the "verify outside the lock" half: run them in full after rebasing onto `origin/factory/phase-1`, before taking `integrate.lock`, and note `git merge-base HEAD origin/factory/phase-1` as the verified base (the head you rebased onto; not `git rev-parse` of origin's ref, which another lane's fetch moves in every worktree). Under the lock, if origin moved and the rebase is clean, do not rerun step 5 on every project: run `dotnet build Surl.slnx -warnaserror`, then `powershell -NoProfile -File Test-AffectedProjects.ps1 -From <verified base>`, which runs only the test projects `Get-AffectedProjects.ps1` names for that range, and the whole fast suite when the script says "FULL SUITE REQUIRED" (a solution-wide file or `Surl.Protocol.Abstractions` changed). The full steps are in `.claude/commands/task-run.md`, "Integration steps".
