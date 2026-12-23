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
`%USERPROFILE%\Surl` (or uses the checkout it sits in), installs the .NET SDK `global.json` asks for, then starts a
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
| Supplementary 8.22.0 | `C:\UpstreamCurl\curl-8.22.0_2-win64-mingw\bin\curl.exe` | `curl-8.22.0_2-win64-mingw.zip` from curl.se ([ADR-0017](../Planning/Decisions/ADR-0017-curl-se-8-22-0-windows-build-as-a-supplementary-build.md), which records its SHA-256). curl.se may offer only its current release, so copy the folder from a computer that has it if the file is gone. |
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
  and three hooks. `refuse-python.ps1` refuses a command that runs Python; `format-cs.ps1` formats an edited C# file;
  `whisper-milestone.ps1` speaks a short phrase, quietly, when a task is done, a commit is made or a branch is deleted
  (create `%USERPROFILE%\.claude\whisper.off` to silence it).
- `.claude/agents/`, `.claude/commands/` and `.claude/skills/`.
- `.mcp.json`, which lists no MCP server.

Personal plugins, skills, MCP servers and Claude's memory folder are not needed. A `.claude/settings.local.json` is one
computer's own and is not committed.

## Linux and macOS

The code builds, tests and publishes on both; CI does so. There you need git and the .NET 10 SDK, then the same `clone`,
`build` and `test` commands. Publishing native AOT needs `clang` and, on Linux, `zlib1g-dev` (on macOS,
`xcode-select --install`).

The tooling is written for Windows. The hooks start `powershell`, which Linux and macOS do not have under that name, so
they do not run there. The board and integration scripts, and `Test-ComputerSetup.ps1` (which needs PowerShell 7 there),
have not been tried on either system. `Record-CurlExchange.ps1 -LibcurlWebSocket` and `-LibcurlRtsp` run only on Windows.
