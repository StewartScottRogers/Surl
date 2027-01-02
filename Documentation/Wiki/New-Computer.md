# Setting up a new computer

From a bare Windows computer to green fast tests, then what each further kind of work needs. A clone of the public
repository and these steps are meant to be enough
([ADR-0231](../Planning/Decisions/ADR-0231-the-repository-holds-everything-needed-to-work-on-surl.md)). As of
2026-12-23 they have not been walked through on a bare computer.

[`Test-ComputerSetup.ps1`](../../Test-ComputerSetup.ps1) says what is still missing, and how to supply it.

## From bare Windows to green fast tests

In Windows PowerShell (`winget` comes with Windows 11):

```powershell
winget install -e --id Git.Git
winget install -e --id Microsoft.DotNet.SDK.10
```

Open a new terminal, so both are on `PATH`, go to the folder that is to hold the checkout, and run:

```powershell
git clone -c core.longpaths=true https://github.com/StewartScottRogers/Surl.git
cd Surl
powershell -NoProfile -ExecutionPolicy Bypass -File .\Test-ComputerSetup.ps1
dotnet build
dotnet test --filter "TestCategory!=Integration"
```

The first build downloads the one NuGet package, MSTest, so it needs the internet. The clone needs no sign-in.

To work with Claude Code, install it and start it in the checkout:

```powershell
winget install -e --id Anthropic.ClaudeCode
claude
```

Claude Code asks you to sign in the first time.

## The check

`Test-ComputerSetup.ps1` only reads: it downloads, installs, signs in and changes nothing. It prints no token, name,
email address or user profile path, so its output can be pasted in public. It exits 1 when something in its first group,
what building and testing requires, is missing, and 0 otherwise. With `-All`, anything missing in any group exits 1.
Asking `gh` whether it is signed in contacts GitHub.

## `hrdrClaudeNative.cmd`, the one-file alternative

`hrdrClaudeNative.cmd`, run on its own on a bare Windows computer, installs or updates git, Node.js, Claude Code,
ByteRover (registering its MCP server with Claude Code), herdr and GitHub Copilot CLI, clones the repository into
`%USERPROFILE%\Surl` (or uses the checkout it sits in, brought up to date from GitHub first), installs the .NET SDK `global.json` asks for, then starts a
herdr server and Claude Code in a herdr pane, with `--dangerously-skip-permissions`.

The board no longer uses herdr (root [CLAUDE.md](../../CLAUDE.md), "Dark factory"), and Surl needs neither ByteRover nor
Copilot CLI. The plain steps above are enough. In an existing checkout, `RunClaude.cmd` starts Claude Code with
`--dangerously-skip-permissions`, so it runs commands without asking.

## Publishing native AOT

```powershell
winget install -e --id Microsoft.VisualStudio.2022.BuildTools --override "--passive --wait --add Microsoft.VisualStudio.Workload.VCTools --includeRecommended"
$env:PATH += ';C:\Program Files (x86)\Microsoft Visual Studio\Installer'
dotnet publish Application/Surl.Console
```

A Visual Studio with "Desktop development with C++" serves as well as the Build Tools. On Arm64 add
`--add Microsoft.VisualStudio.Component.VC.Tools.ARM64` inside the `--override` value. The `PATH` line lets the publish
find `vswhere.exe`, and lasts for that terminal. See [Native AOT and debugging](Native-AOT-And-Debugging.md).

## Recording upstream curl and the local conformance tests

The fast tests need none of this. A conformance test whose pinned build is absent reports Inconclusive.

**Downloading a pinned build needs Stewart's approval first**
([ADR-0003](../Planning/Decisions/ADR-0003-upstream-curl-is-surls-only-oracle.md)),
and pinning a different one is a decision recorded in an ADR. A copy taken from a computer that already has the file is
as good as a download: [`UpstreamCurlBuilds.json`](../../UpstreamCurlBuilds.json) names each file by path and SHA-256,
and the check compares both.

Windows x64:

| Build | Where it goes | Where it comes from |
| --- | --- | --- |
| Reference 8.21.0 `curl.exe` and `libcurl-4.dll` | `C:\Program Files\Git\mingw64\bin\` | Git for Windows. Git 2.56 and later delete that folder: take `mingw64/` from `Git-2.55.0.5-64-bit.tar.bz2` of the git-for-windows release `v2.55.0.windows.5` and copy it to `C:\Program Files\Git\mingw64` (as administrator). Stewart approved this exact file on 2026-11-04; tell them when you do it again. A later Git update can delete it again ([Running the repository](Running-The-Repository.md), "Traps"). |
| Supplementary 8.22.0 | `C:\UpstreamCurl\curl-8.22.0_2-win64-mingw\bin\curl.exe` | `curl-8.22.0_2-win64-mingw.zip` from curl.se ([ADR-0017](../Planning/Decisions/ADR-0017-curl-se-8-22-0-windows-build-as-a-supplementary-build.md), which records its SHA-256). From <https://curl.se/windows/dl-8.22.0_2/curl-8.22.0_2-win64-mingw.zip>, which still answered on 2026-12-23. An old computer must never be the only source: if the file is ever gone, pin a newer build by ADR, with Stewart's approval. |
| Supplementary static 8.21.0 | `C:\UpstreamCurl\static-curl-8.21.0-windows-x86_64\curl.exe` | `curl-windows-x86_64-8.21.0.tar.xz` of the stunnel/static-curl release `8.21.0` ([ADR-0030](../Planning/Decisions/ADR-0030-static-curl-8-21-0-windows-build-as-a-supplementary-build-for-smb.md), which records its SHA-256). |

The other platforms' reference builds are stunnel/static-curl assets too
([ADR-0016](../Planning/Decisions/ADR-0016-the-linux-and-macos-upstream-curl-builds-and-how-ci-obtains-them.md)). The
`linux-x64` OpenLDAP and Debug builds, and the libtest program, are built from pinned sources in Docker by
`Build-OpenLdapUpstreamCurl.ps1` and `Build-DebugUpstreamCurl.ps1`; the GSSAPI test also needs `kinit` (Ubuntu's
`krb5-user`). The check prints the source of every build that is missing on the computer it runs on.

## Working the board, merging and releasing

```powershell
winget install -e --id GitHub.cli
gh auth login
git config --global user.name "<your name>"
git config --global user.email "<your email>"
```

Pushing, dispatching workflows and releasing need a GitHub account with write access to the repository; reading and
building do not. No sign-in is held in the repository. Then read [Running the Surl repository](Running-The-Repository.md).

If git says "not a git repository: C:\Program Files\Git\cmd", the terminal inherited a wrong `GIT_DIR`: run
`Remove-Item env:GIT_DIR`.

## What Claude Code gets from the repository

Nothing has to be copied from another computer:

- [CLAUDE.md](../../CLAUDE.md), and `.claude/rules/`.
- `.claude/settings.json`: which commands run without asking, which ask and which are refused, one environment setting,
  and four hooks. `update-checkout.ps1` brings the checkout up to date from GitHub when a session starts, and only when that
  loses nothing; `refuse-python.ps1` refuses a command that runs Python; `format-cs.ps1` formats an edited C# file;
  `whisper-milestone.ps1` speaks a short phrase, quietly, when a task is done, a commit is made or a branch is deleted
  (create `%USERPROFILE%\.claude\whisper.off` to silence it). Each hook entry calls `.claude/hooks/front-door.ps1`, which
  starts the hook and, when it is broken or does not finish in time, says so and lets the tool call carry on;
  `.claude/hooks/Test-HookFrontDoor.ps1` checks that, and `.claude/hooks/Test-HooksInClaudeCode.ps1` checks it inside a
  real Claude Code, with no sign-in. The `Hook compatibility` workflow runs both on the newest Claude Code release and
  the two before it when the hooks change, and on the newest daily, when it also files an issue for a release newer than
  the tested one. A hook that fails three times in a row is not run again, and the
  front door says so, until its script or Claude Code changes. To reset it at once, delete the file the message names,
  in `darkfactory\surl-hook-failures` under `%LOCALAPPDATA%` (`~/.local/share` without it).
- `.claude/agents/`, `.claude/commands/` and `.claude/skills/`.
- `.mcp.json`, which lists no MCP server.

Personal plugins, skills, MCP servers and Claude's memory folder are not needed. A `.claude/settings.local.json` is one
computer's own and is not committed.

## Going back to the previous hook release

When the current hooks misbehave, run this in the root of the checkout, then start Claude Code again:

```powershell
git restore --overlay --source=740815150 -- .claude/hooks .claude/settings.json
```

It puts the hook scripts, the front door among them, and the whole of `.claude/settings.json` back as they were in the
previous hook release (`740815150`, BL-3271). It rewrites no history and deletes no file, but it overwrites uncommitted
changes to those files. The restored front door still names a broken hook, but turns none off after three failures and
reads no failure file. The change is not committed: it holds for this checkout until you undo it with
`git restore --source=HEAD -- .claude/hooks .claude/settings.json`.

The command was run in a throwaway worktree on 2027-01-01, and the restored scripts were then run by hand, not by
Claude Code. [`tested-claude-code.txt`](../../.claude/hooks/tested-claude-code.txt) says which Claude Code releases the
current hooks were tested on. A change that makes a new hook release updates that file and the commit named here.

To stop the hooks without going back, create the file `darkfactory\tools-off` under `%LOCALAPPDATA%`; it turns off all
our tools, not only these hooks.

## Retiring a computer

Before a computer is given up, settle everything about Surl that is only on it. Do this on the old computer, in its
checkout:

```powershell
git fetch origin --tags
powershell -NoProfile -ExecutionPolicy Bypass -File .\Test-ReadyToRetire.ps1
```

[`Test-ReadyToRetire.ps1`](../../Test-ReadyToRetire.ps1) only reads. It looks at the main checkout and every worktree,
asks origin which branches and tags it has (`git ls-remote`), and lists each kind of thing that may exist only here, with
its count and a command that shows it. It exits 1 while any kind has something in it, or something could not be checked,
and 0 when there is nothing. It cannot record what you decided, so once you have chosen to give something up it goes on
reporting it until it is gone: retiring with exit 1 is your call, made item by item.

| It lists | Settle it by |
| --- | --- |
| Uncommitted and untracked paths | committing and pushing what you want, to a branch of its own |
| Operations left half done | finishing the merge, rebase, cherry-pick, revert or bisect, or aborting it (aborting discards the conflict resolutions made so far) |
| Commits on no branch or tag of origin | `git push origin <commit>:refs/heads/<new branch>` for each line of work worth keeping. A patch already on `master` is evidence that it is not needed, not proof |
| Stashes | `git push origin <stash commit>:refs/heads/<new branch>` keeps one, though not the untracked files saved in it, which are in its third parent (`<stash commit>^3`). That its task is Done is evidence that it is not needed, not proof |
| Tags only here | `git push origin <tag>`. A `v*` tag starts a release ([Running the repository](Running-The-Repository.md), "Releasing"), so ask first |
| Tasks in Tasks/Doing | finishing each, or moving it to Blocked or Backlog with what was learned, and pushing |
| Integrate lock and queue tickets | letting the work that holds them finish |
| Ignored paths | looking at each, and copying by hand what you want to keep. git never carries them. The script names `data/` and never opens it |
| Files beside the checkout | looking in `..\<checkout>.lanes` and any other `<checkout>.*` folder. `<checkout>.logs` is noted and not counted |
| Claude's memory notes | reading them, and committing what the repository does not already say ([ADR-0231](../Planning/Decisions/ADR-0231-the-repository-holds-everything-needed-to-work-on-surl.md)) |
| `.claude/settings.local.json` | reading it, and carrying over any setting you want |

A public repository: push nothing that holds a secret or a personal detail, and read a diff before pushing it.

Safe to leave behind: `bin`, `obj`, `.vs` and `TestResults` folders, worktrees that hold nothing uncommitted or ignored, and the logs.
The script does not look for commits that no branch, tag or worktree names (a dropped stash, a deleted branch), files
marked assume-unchanged or skip-worktree, this repository's own git settings and hooks, or anything outside the checkout,
its worktrees, the folders beside it and Claude's memory folder.

Last, sign out on the old computer, because the repository is public but your accounts are not:

- `gh auth logout`.
- The git credential for GitHub: in Windows, remove the `git:https://github.com` entries in Credential Manager. Revoke
  any personal access token or SSH key made for this computer in your GitHub settings.
- Claude Code: run `/logout` inside `claude`.

Signing out and deleting the checkout cannot be undone for anything you did not push.

## Linux and macOS

The code builds, tests and publishes on both; CI does so. There you need git and the .NET 10 SDK, then the same `clone`,
`build` and `test` commands. Publishing native AOT needs `clang` and, on Linux, `zlib1g-dev` (on macOS,
`xcode-select --install`).

The task board and integration scripts (`.claude/skills/task-board/`, `Get-AffectedProjects.ps1` and
`Test-AffectedProjects.ps1`) and `Test-ComputerSetup.ps1` run there too, in PowerShell 7: where a document says
`powershell`, type `pwsh`. [`board-scripts.yml`](../../.github/workflows/board-scripts.yml) checks them on Windows,
Linux and macOS for a pull request that changes them, and by hand. `dispatch-workflow.ps1` is checked as a dry run
only. The hooks start `powershell`, which Linux and macOS do not have under that name, so they do not run there, and
`Record-CurlExchange.ps1 -LibcurlWebSocket` and `-LibcurlRtsp` run only on Windows.
