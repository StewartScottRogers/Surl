# Running the Surl repository

What a session has to know to work the board, merge and release, beyond the rules in the root
[CLAUDE.md](../../CLAUDE.md). It is kept here, and not in one computer's notes, so that any clone has it
([ADR-0231](../Planning/Decisions/ADR-0231-the-repository-holds-everything-needed-to-work-on-surl.md)). Add to it in the
session that learns something, and delete what stops being true. Open work belongs on the task board, not here.

Giving up a computer: [Retiring a computer](New-Computer.md#retiring-a-computer).

## Stewart's standing choices

| Choice | Said |
| --- | --- |
| Task subagents run on Sonnet. Opus is for one stuck step, then back again: tokens are the limit, not quality. | 2026-11-11 |
| A subagent may file follow-up tasks nobody planned. Do not ask; mention them in the report. | 2026-09-30 |
| Every protocol is secure by default. A test loosens authentication only with an option given when surl starts. Anonymous reads over HTTP, Gopher and TFTP stay allowed; a protocol insecure by design is left as it is. There is no umbrella `--insecure`. | 2026-09-29 |
| Protocols that do the same job share one store, and one configuration model covers the command line, `-K`, `Surl.Api` and `Surl.Mcp`. Never give a server a private store where a shared one fits. | 2026-11-04 |
| The Gource video is 4K at most, never 8K. | 2026-10-01 |
| Anything the tooling speaks aloud says "Surl", because another repository's factory may use the same voice. | 2026-09-29 |
| `Build and test` and `Upstream test cases` on macOS are required checks on `master`: "yes, make the Surl macOS jobs required". | 2027-01-01 |
| At most 9 subagents and 64 GB of RAM for Surl on the 128 GB machine it was set for. On a smaller computer use fewer: `task-board.ps1 capacity` gives a limit, and free memory decides. | 2026-12-03 |

## Working the board with subagents

- **Paste the lock steps whole.** Use the block in `.claude/commands/task-run.md`. The `integrate-queue.ps1 acquire` that
  prints `ACQUIRED` *is* the acquire. A poll loop that made the lock itself once waited 33 minutes for its own lock, and a
  leftover retry loop once took it again after its task had finished. Never pipe the acquire: piping the old `New-Item`
  into `Out-Null` hid a failure.
- **Work the board from one computer at a time.** The lock and queue sit beside one main checkout, so another clone does
  not see them ([ADR-0231](../Planning/Decisions/ADR-0231-the-repository-holds-everything-needed-to-work-on-surl.md)).
- **A lock left behind by a subagent that died** stays until someone clears it: nothing removes a lock as stale. Confirm
  that its holder has stopped, then `integrate-queue.ps1 release -TaskId <holder>`. A lock with no `holder.txt` was made
  by hand; delete that folder only when you know who made it and that it has stopped.
- **Measure coverage before the lock, and before ticking the box.** Run `Measure-CodeQuality.ps1 -Library` with the full
  assembly name (`Surl.Content.UnitLibrary`). A short name reports "0 failing across 0 assemblies", which measured nothing.
- **Never stop a process by name.** `taskkill /IM testhost.exe` ended other subagents' test runs. Stop only a PID you
  started.
- **Look for hung tests.** When a subagent has waited over 25 minutes for tests, check the CPU time of its worktree's
  `testhost`, stop those PIDs, and rerun with `--blame-hang-timeout 5m`.
- **Remove finished worktrees.** A copy of the projects under `.claude/worktrees` can make `ProtocolIsolationTests` fail in
  the main checkout with "should exist exactly once". Check that a worktree is clean and its commits are pushed first.
- **Commit, then pull.** Do not `git stash pop` in the main checkout: it applies whatever stash is on top.
- **Describe a task fully.** Never leave part of its description in a stash: a stash is on one computer only.
- **Look for duplicate IDs** after filing while others work: `task-board.ps1 status` shows them, and `dedupe` renumbers.
- **`task-board.ps1` takes one command** of `status`, `next`, `capacity`, `next-id`, `next-adr`, `new`, `move`,
  `close-split`, `archive` and `dedupe`.
- **Keep the board page current** with `.claude\skills\task-board\publish-board.ps1`: on its own after a claim, move or
  landing, with `-Id` and `-Step` when what is being done on a task changes, and with `-Watch` in the background while a
  task is in `Doing`. The watch ends after two hours, so start it again. Without it the page marks every lane stale after
  10 minutes. "no step recorded" on a lane means nobody has said what it is doing.

## Merging to `master`

`master` is protected: no force push, no deletion, administrators included. It requires `Build and test` on Windows, Ubuntu
and macOS, `Upstream test cases` on Ubuntu and macOS, and `VM socket integration tests` on Ubuntu. Renaming one of those
jobs in `ci.yml` blocks every merge until the protection names the new job. No review is required.

**The protection is not the whole rule.** `CI` has jobs the protection does not name. Merge only when the whole `CI` run of
the pull request's head commit has ended in `success`. Before the macOS jobs were required, pull request 261 was merged
while they still ran, and its macOS tests then failed on `master` (audit finding AF-0035). Ask, and merge only on
`completed success`:

```
gh run list --workflow CI --commit <head sha> --event pull_request --limit 1 --json status,conclusion
gh pr merge <number> --merge --match-head-commit <head sha> --delete-branch
```

Never use `gh pr merge --auto`, which waits for the required checks only. When a `CI` run on a merge pull request fails,
file a task for it within 30 minutes of the run ending.

GitHub is often short of Apple silicon Macs. A macOS job that is `cancelled` with "not acquired by Runner" ran nothing and
is not a failure: `gh run rerun <run> --failed` asks again. It is not a pass either: merge after the rerun has passed.

## Releasing

1. **Choose the version.** From `1.0.0` on, Surl publishes full releases, not previews (Stewart, 2026-12-29): a version has no
   hyphen, because `release.yml` marks one with a hyphen as a pre-release. Raise the last number for fixes, the middle one
   for new features, and the first one for a change that breaks what users have. Look at the Curl port's version on nuget.org first: the two are kept the same where they can be. Never
   go lower than the newest version. Stewart confirms the number.
2. **Add the rows.** Copy the *Current* table's rows, with the new version, into the Releases table of
   `Documentation/Conformance/Upstream-Test-Case-Pass-Rate.md`, and merge that to `master`. Without them the workflow fails.
3. **Look at the macOS job first.** `release.yml` runs the same tests as `Build and test (macos-latest)` on a Mac and
   publishes nothing when they fail. Tag only once that job has passed on the commit, or on one with the same code.
4. **Tag that merge commit** `v<version>` and push the tag. Do not create a draft release first: `release.yml` takes any
   release of that name for a finished one and attaches no files.
5. **Wait for `release.yml`.** It builds, tests, creates the GitHub release and pushes three packages to nuget.org through
   trusted publishing, which needs no secret. A pushed version is permanent. When Publish has no Mac, the conformance job
   for the same platform fails with "Artifact not found"; rerun both. "Unable to download artifact(s) ... Request timeout"
   is a GitHub fault; rerun it.
6. **Check it.** The release's files, and the three packages on nuget.org, whose index can lag by several minutes.
7. **Update `DOWNLOAD.md` and `README.md`** with the new version, its date and any platform it has no files for.
8. **Tell the Surly book's session,** when there is one, the tag, its commit and the release address: the book pins each
   Surl release. Never commit in the Surly repository. If no such session is there, tell Stewart.

## Traps

- **Windows Defender.** Do not build, unpack, copy or scan on this computer a file that Defender detects, or a variant of
  one, unless Stewart has first been told which alerts will appear and has said yes. Use a container or a GitHub runner.
  Nobody clicks Allow or Restore on a quarantined item or changes Defender's settings. (Chief of Staff's broadcast of
  2027-01-01, after another repository's testing raised trojan alerts without warning.)

- **"not a git repository: C:\Program Files\Git\cmd".** The shell inherited a wrong `GIT_DIR`. Run
  `Remove-Item env:GIT_DIR` first, or start again from a new terminal.
- **Conformance tests turn Inconclusive, "is not installed: ...\mingw64\bin\curl.exe".** Git for Windows 2.56 and later
  delete the folder the pinned Windows curl is in. Take `mingw64/` from the `Git-2.55.0.5-64-bit.tar.bz2` of the
  git-for-windows release `v2.55.0.windows.5`, check both SHA-256 values against `UpstreamCurlBuilds.json`, and copy it to
  `C:\Program Files\Git\mingw64`. Stewart approved this exact file on 2026-11-04; tell them when you do it again.
  Writing there needs administrator rights. Without them, keep the same files in
  `%LOCALAPPDATA%\Surl\upstream-curl-git-2.55.0.5\mingw64` and pass that `curl.exe` to `Record-CurlExchange.ps1` with
  `-Curl`; look there before downloading. The conformance tests that use the pinned default path stay Inconclusive.
- **Another repository's factory may be running.** Match a process by the full path of this checkout, never by a script's
  name alone.
