@echo off
setlocal EnableDelayedExpansion

REM  Anchor to this script's own folder so every step runs relative to where the
REM  .cmd lives, not the caller's current directory (%~dp0 is that folder, with a
REM  trailing backslash). This makes the launched herdr server and all path
REM  detection deterministic no matter where the script is invoked from.
cd /d "%~dp0"

REM =============================================================================
REM  hrdrClaudeNative.cmd  --  one-file portable Claude-in-herdr dev bootstrap
REM =============================================================================
REM
REM  WHAT THIS IS
REM  ------------
REM  A single, self-contained batch file. Email it to yourself, run it on a bare
REM  Windows machine, and in one execution it stands up a working dev environment
REM  for the Surl project -- no other files required.
REM
REM  It performs these steps, each a no-op if already satisfied:
REM
REM      [1/8] Ensure git            (installs via winget if missing, or from GitHub
REM                                   when winget cannot)
REM      [2/8] Ensure Node.js / npm  (installs/updates the LTS release via winget, or
REM                                   from nodejs.org when winget cannot)
REM      [3/8] Ensure Claude Code    (installs/updates via npm)
REM      [4/8] Ensure ByteRover      (installs/updates byterover-cli via npm and
REM                                   registers `brv mcp` with Claude Code)
REM      [5/8] Ensure herdr         (installs/updates the terminal multiplexer, and
REM                                   GitHub Copilot CLI via npm for its hook)
REM      [6/8] Clone / update repo   (into %USERPROFILE%\Surl) and ensure the .NET SDK
REM                                   its global.json asks for (via winget, or from
REM                                   Microsoft's dotnet-install script)
REM      [7/8] Ensure herdr server   (starts a compatible one if needed)
REM      [8/8] Launch Claude         (as a tracked pane anchored to the repo, in
REM                                   the herdr workspace named after its folder,
REM                                   with access to its "<folder>.*" siblings)
REM
REM  Claude shows up as a tracked "Claude" pane in herdr's sidebar; its live state
REM  (idle / working / blocked) is reported by herdr's native Claude integration
REM  hook. Step [5/8] guarantees both the "claude" and "copilot" integration hooks
REM  are installed, running each install unless status confirms it already is.
REM
REM  WHERE IT RUNS THE REPO FROM
REM  ---------------------------
REM  * Launched from inside ANY git checkout -> uses that checkout, whatever
REM    repository it belongs to. No path in this file is hard-coded. It is first
REM    brought up to date from GitHub by .claude\hooks\update-checkout.ps1, when the
REM    checkout has that script; unsaved and unpushed work is left alone.
REM  * Launched from anywhere else (e.g. Downloads) -> clones a fresh copy into
REM    %USERPROFILE%\Surl.
REM
REM  REQUIREMENTS ON A BARE MACHINE
REM  ------------------------------
REM  * An internet connection. Everything else is downloaded, including every npm
REM    package this script uses and the libraries those packages depend on.
REM  * winget (ships with Windows 10 1809+ / Windows 11) installs git and Node.js
REM    when it is there, and the .NET SDK; those installs may raise a UAC prompt.
REM    Without it they are downloaded from GitHub, nodejs.org and Microsoft, which
REM    needs no admin rights.
REM  * The repo is public, so cloning needs no credentials.
REM  * Claude Code will ask you to sign in on first run -- that cannot be baked in.
REM
REM  THE MODEL
REM  ---------
REM  Always the newest Sonnet. "sonnet" is a moving alias that Claude Code resolves to
REM  the newest Sonnet release it knows at launch, and step [3/8] updates Claude Code
REM  first. A CLAUDE_MODEL that is already set is replaced on purpose: a shell started
REM  from RunClaude.cmd carries "opus", and this script would otherwise inherit it.
REM
REM  IMPLEMENTATION NOTE
REM  -------------------
REM  Batch has no exceptions, so every fatal condition sets ERRMSG and jumps to the
REM  ":die" handler at the bottom, which prints the message, keeps the window open
REM  (so a double-click user can read it), and exits with code 1.
REM =============================================================================


REM -----------------------------------------------------------------------------
REM  Configuration
REM -----------------------------------------------------------------------------
set "CLAUDE_MODEL=sonnet"
set "REPO_URL=https://github.com/StewartScottRogers/Surl.git"
set "DEFAULT_REPO_DIR=%USERPROFILE%\Surl"
set "HERDR_WORKSPACE_LABEL=Surl"

REM  Decide which checkout to use. %~dp0 is the folder this script lives in (with a
REM  trailing backslash, which we strip so the path quotes cleanly later). If that
REM  folder is any git checkout we use it in place -- nothing here is tied to one
REM  project -- otherwise we fall back to the clone location and clone in step 6.
set "SELF_DIR=%~dp0"
if "%SELF_DIR:~-1%"=="\" set "SELF_DIR=%SELF_DIR:~0,-1%"
set "REPO_DIR=%DEFAULT_REPO_DIR%"
if exist "%SELF_DIR%\.git" set "REPO_DIR=%SELF_DIR%"

REM  Bring that checkout up to date from GitHub before anything else, then start this
REM  file again, because the update may have replaced it and cmd reads a batch file as
REM  it runs. The block is read whole, so replacing the file is safe. Without git yet,
REM  step 6 or Claude's own session-start hook does it. The mark is cleared so that
REM  nothing started from here inherits it.
set "CHECKOUT_UPDATED="
if defined SURL_CHECKOUT_UPDATED set "CHECKOUT_UPDATED=1"
set "SURL_CHECKOUT_UPDATED="
where git >nul 2>nul || goto :checkout_done
if not exist "%REPO_DIR%\.claude\hooks\update-checkout.ps1" goto :checkout_done
if not defined CHECKOUT_UPDATED (
    set "SURL_CHECKOUT_UPDATED=1"
    echo Bringing "%REPO_DIR%" up to date from GitHub ...
    powershell -NoProfile -ExecutionPolicy Bypass -File "%REPO_DIR%\.claude\hooks\update-checkout.ps1"
    call "%~f0" %*
    exit /b
)
:checkout_done

REM  winget is our installer for git and Node.js. Locate it once; a blank WINGET means
REM  "not available", and both are then downloaded from their official sites instead.
set "WINGET="
where winget >nul 2>nul && set "WINGET=winget"


REM -----------------------------------------------------------------------------
REM  [1/8]  Ensure git  (needed to clone the repo, and by Claude Code for its bash)
REM -----------------------------------------------------------------------------
REM  PATH goes first, so git is found right after an install and the programs started
REM  below find it too. Missing -> install with winget; if winget is absent, fails or
REM  hangs, download the official PortableGit from GitHub instead (no admin rights).
echo [1/8] Checking for git ...
set "GIT_PORTABLE_DIR=%LOCALAPPDATA%\Programs\git-portable"
set "PATH=%PATH%;%ProgramFiles%\Git\cmd;%GIT_PORTABLE_DIR%\cmd"
set "GIT=git"
where git >nul 2>nul && goto :git_ready

echo       git not found - installing ...
if defined WINGET call :winget_install Git.Git
where git >nul 2>nul && goto :git_ready
call :portable_git
where git >nul 2>nul && goto :git_ready
set "ERRMSG=git could not be installed by winget or downloaded from GitHub. Check your network connection, or install Git for Windows from git-scm.com, then retry."
goto :die

:git_ready


REM -----------------------------------------------------------------------------
REM  [2/8]  Ensure Node.js / npm  (needed to install Claude Code), then update it
REM -----------------------------------------------------------------------------
REM  Node counts as present only when BOTH `node --version` and `npm --version` run.
REM  Missing or broken -> install the LTS release with winget; if winget is absent,
REM  fails or hangs, download the official zip from nodejs.org instead (no admin
REM  rights), check it against the published SHA-256 and unpack it into
REM  NODE_PORTABLE_DIR. Present but older than the newest LTS -> update it the way it
REM  was installed. An update is skipped when nodejs.org cannot be reached, when a
REM  version manager (nvm, fnm, Volta ...) owns node, or while any node.exe is
REM  running, because the installer would close or break that program.
REM
REM  PATH goes first: every lookup below uses it, `claude` resolves through it, and a
REM  herdr server started later inherits it for its panes.
echo [2/8] Checking for Node.js / npm ...
set "NODE_PORTABLE_DIR=%LOCALAPPDATA%\Programs\nodejs-portable"
set "PATH=%PATH%;%ProgramFiles%\nodejs;%NODE_PORTABLE_DIR%;%APPDATA%\npm"

REM  NODE_LATEST is the newest LTS version (e.g. v24.1.0), blank when offline.
set "NODE_LATEST="
for /f "usebackq delims=" %%V in (`powershell -NoProfile -Command "[Net.ServicePointManager]::SecurityProtocol='Tls12'; try { (Invoke-RestMethod https://nodejs.org/dist/index.json -TimeoutSec 20 -UseBasicParsing | ForEach-Object { $_ } | Where-Object { $_.lts } | Sort-Object { [version]$_.version.TrimStart('v') } | Select-Object -Last 1).version } catch { }"`) do set "NODE_LATEST=%%V"

call :locate_node
if defined NPM goto :node_update

echo       Node.js not found - installing ...
if defined WINGET call :winget_install OpenJS.NodeJS.LTS
call :locate_node
if defined NPM goto :node_ready
call :portable_node
call :locate_node
goto :node_ready

:node_update
if not defined NODE_LATEST (
    echo       could not reach nodejs.org - keeping Node.js !NODE_VERSION!
    goto :node_ready
)
set "NODE_OUTDATED="
for /f "usebackq delims=" %%O in (`powershell -NoProfile -Command "if ([version]$env:NODE_VERSION.TrimStart('v') -lt [version]$env:NODE_LATEST.TrimStart('v')) { 'yes' }"`) do set "NODE_OUTDATED=%%O"
if not defined NODE_OUTDATED (
    echo       Node.js !NODE_VERSION! is up to date
    goto :node_ready
)
set "NODE_UPDATER="
if /I "%NODE_DIR%"=="%ProgramFiles%\nodejs\" if defined WINGET set "NODE_UPDATER=:winget_install OpenJS.NodeJS.LTS"
if /I "%NODE_DIR%"=="%NODE_PORTABLE_DIR%\" set "NODE_UPDATER=:portable_node"
if not defined NODE_UPDATER (
    echo       Node.js !NODE_VERSION! in "!NODE_DIR!" is older than !NODE_LATEST!, but this script cannot update it - leaving it
    goto :node_ready
)
tasklist /FI "IMAGENAME eq node.exe" 2>nul | findstr /I /C:"node.exe" >nul
if not errorlevel 1 (
    echo       Node.js !NODE_LATEST! is available, but !NODE_VERSION! is in use - close programs using node.exe and rerun to update
    goto :node_ready
)
echo       updating Node.js %NODE_VERSION% to %NODE_LATEST% ...
call %NODE_UPDATER%
call :locate_node
REM  An update that left no working Node behind is repaired from nodejs.org.
if not defined NPM call :portable_node
if not defined NPM call :locate_node

:node_ready
if not defined NPM (
    set "ERRMSG=Node.js could not be installed by winget or downloaded from nodejs.org. Check your network connection, or install Node.js LTS from nodejs.org, then retry."
    goto :die
)

REM  Global npm commands (claude, brv, copilot) live in npm's global folder, which is
REM  %APPDATA%\npm unless the user configured another one.
set "NPM_GLOBAL_DIR=%APPDATA%\npm"
for /f "delims=" %%D in ('npm prefix -g 2^>nul') do set "NPM_GLOBAL_DIR=%%D"
if not exist "%NPM_GLOBAL_DIR%" mkdir "%NPM_GLOBAL_DIR%"
set "PATH=%PATH%;%NPM_GLOBAL_DIR%"


REM -----------------------------------------------------------------------------
REM  [3/8]  Ensure Claude Code  (npm global package), then update it
REM -----------------------------------------------------------------------------
REM  Present -> best-effort update with its own updater, which also handles a copy that
REM  npm did not install. Missing, or not running -> install from npm.
echo [3/8] Checking for Claude Code ...
where claude >nul 2>nul
if not errorlevel 1 (
    echo       updating Claude Code ...
    call claude update <nul 2>nul
)
call :ensure_npm_package "@anthropic-ai/claude-code" claude "@anthropic-ai/claude-code"
if errorlevel 1 (
    set "ERRMSG=npm could not install a working Claude Code. Check your network connection and npm's output above, then retry."
    goto :die
)


REM -----------------------------------------------------------------------------
REM  [4/8]  Ensure ByteRover  (byterover-cli, npm global), and its MCP server
REM -----------------------------------------------------------------------------
REM  ByteRover's CLI replaces the older @byterover/cipher MCP server. Install or update
REM  it, then make Claude Code's user-scope MCP list name "byterover" (`brv mcp`) and
REM  drop any "cipher" entry left from before. `brv` is an npm .cmd shim, so the server
REM  is registered as `cmd /c brv mcp`: Claude Code on Windows cannot spawn a .cmd shim
REM  directly. `claude mcp get` decides whether the entry already exists, so a rerun
REM  leaves it alone -- including the entry byterover-cli's own install may write
REM  (`node ...\byterover-cli\bin\run.js mcp`), which works too. ByteRover asks you to
REM  sign in (`brv login`) on first use -- that cannot be baked in.
echo [4/8] Checking for ByteRover ...
call :ensure_npm_package byterover-cli brv "esbuild" update
if errorlevel 1 (
    set "ERRMSG=npm could not install a working byterover-cli. Check your network connection and npm's output above, then retry."
    goto :die
)
call claude mcp get cipher >nul 2>nul
if not errorlevel 1 (
    echo       removing the old cipher MCP server ...
    call claude mcp remove cipher --scope user >nul 2>nul
)
call claude mcp get byterover >nul 2>nul
if errorlevel 1 (
    echo       registering the ByteRover MCP server with Claude Code ...
    call claude mcp add --scope user byterover -- cmd /c brv mcp
)


REM -----------------------------------------------------------------------------
REM  [5/8]  Ensure herdr, update it, and install its Claude integration hook
REM -----------------------------------------------------------------------------
REM  Locate herdr on PATH first, then at its default install location. If missing,
REM  run the official Windows installer (a PowerShell script that drops versioned
REM  binaries under %USERPROFILE%\.herdr and points %LOCALAPPDATA%\Programs\Herdr\
REM  bin at the current one), then probe the known path again.
echo [5/8] Checking for herdr ...
set "HERDR="
where herdr >nul 2>nul && set "HERDR=herdr"
if not defined HERDR if exist "%LOCALAPPDATA%\Programs\Herdr\bin\herdr.exe" set "HERDR=%LOCALAPPDATA%\Programs\Herdr\bin\herdr.exe"
if defined HERDR goto :herdr_ready

echo       herdr not found - installing ...
powershell -ExecutionPolicy Bypass -NoProfile -Command "irm https://herdr.dev/install.ps1 | iex"
where herdr >nul 2>nul && set "HERDR=herdr"
if not defined HERDR if exist "%LOCALAPPDATA%\Programs\Herdr\bin\herdr.exe" set "HERDR=%LOCALAPPDATA%\Programs\Herdr\bin\herdr.exe"

:herdr_ready
if not defined HERDR (
    set "ERRMSG=herdr could not be installed or located. Install it from herdr.dev, or add its bin directory to PATH, then retry."
    goto :die
)

REM  Keep herdr current (best-effort; ignore failures on an offline/pinned box).
echo       updating herdr ...
"%HERDR%" update 2>nul

REM  Guarantee both native integration hooks are installed -- "claude" so the pane
REM  reports Claude's state in the sidebar, and "copilot" alongside it. Each is
REM  ensured idempotently: we install unless `integration status` EXPLICITLY reports
REM  that hook as already installed, so any uncertainty (unreadable status, changed
REM  wording) errs on the side of running the install rather than skipping it. An
REM  already-installed hook that status confirms is left untouched (no needless churn).
REM  The copilot hook needs GitHub Copilot CLI, another npm package. Claude runs without
REM  it, so a failed install is reported and only that hook is skipped.
call :ensure_integration claude
call :ensure_npm_package "@github/copilot" copilot "@github/copilot" update
if errorlevel 1 (
    echo       GitHub Copilot CLI could not be installed - skipping its herdr hook
) else (
    call :ensure_integration copilot
)


REM -----------------------------------------------------------------------------
REM  [6/8]  Clone or update the repo  (skipped when using an in-place checkout)
REM -----------------------------------------------------------------------------
REM  A checkout that was there at the start is already up to date (see Configuration).
REM  This clones the DEFAULT location when it is missing, and pulls it when it could
REM  not be updated then, because git was not installed yet or the clone is an old one.
echo [6/8] Preparing the repository ...
if /I not "%REPO_DIR%"=="%DEFAULT_REPO_DIR%" goto :repo_ready
if defined CHECKOUT_UPDATED goto :repo_ready

if exist "%REPO_DIR%\.git" (
    echo       updating existing checkout ...
    "%GIT%" -C "%REPO_DIR%" pull --ff-only
) else (
    echo       cloning into "%REPO_DIR%" ...
    "%GIT%" clone -c core.longpaths=true "%REPO_URL%" "%REPO_DIR%"
    if errorlevel 1 (
        set "ERRMSG=could not clone %REPO_URL%. Check your network connection and retry."
        goto :die
    )
)

:repo_ready
if not exist "%REPO_DIR%\.git" (
    set "ERRMSG=no repo checkout found at %REPO_DIR%."
    goto :die
)

REM  List the messages from the linked repositories (Messages\README.md). This never stops the launch.
REM  Delayed expansion is off for it, because it would swallow the "!" that makes git run its own shell.
setlocal DisableDelayedExpansion
if exist "%REPO_DIR%\Messages\messages.sh" "%GIT%" -C "%REPO_DIR%" -c "alias.messages=!sh Messages/messages.sh" messages check
endlocal

REM  The .NET SDK builds and tests the repo. `dotnet --version`, run in the repo, fails
REM  unless an installed SDK satisfies its global.json, so it decides whether one is
REM  missing; a repo without a global.json needs none. Claude runs without the SDK, so a
REM  failed install is reported and the launch goes on.
if not exist "%REPO_DIR%\global.json" goto :dotnet_done
echo       checking for the .NET SDK ...
set "DOTNET_PORTABLE_DIR=%LOCALAPPDATA%\Programs\dotnet-portable"
set "PATH=%PATH%;%ProgramFiles%\dotnet"
call :locate_dotnet
if defined DOTNET_VERSION goto :dotnet_ready
echo       no .NET SDK satisfies global.json - installing ...
set "DOTNET_MAJOR="
for /f "usebackq delims=" %%M in (`powershell -NoProfile -Command "([string](Get-Content -Raw -LiteralPath (Join-Path $env:REPO_DIR 'global.json') | ConvertFrom-Json).sdk.version).Split('.')[0]"`) do set "DOTNET_MAJOR=%%M"
if defined WINGET if defined DOTNET_MAJOR call :winget_install Microsoft.DotNet.SDK.%DOTNET_MAJOR%
call :locate_dotnet
if defined DOTNET_VERSION goto :dotnet_ready
call :portable_dotnet
call :locate_dotnet
if defined DOTNET_VERSION goto :dotnet_ready
echo       the .NET SDK could not be installed - Claude will start, but cannot build the repo
goto :dotnet_done

:dotnet_ready
echo       .NET SDK %DOTNET_VERSION% is ready

:dotnet_done


REM -----------------------------------------------------------------------------
REM  [7/8]  Ensure a COMPATIBLE herdr server is running to host the pane
REM -----------------------------------------------------------------------------
REM  A server from an older herdr build still answers "status: running" but also
REM  "private_protocol_compatible: no" (its wire protocol is older than this
REM  client's). Every pane/agent API call against such a server fails with
REM  protocol_mismatch, so we treat "running but not compatible" as not-ready: stop
REM  it here, then fall through to start a fresh one on the current build.
REM
REM  We match private_protocol_compatible specifically, NOT a bare "compatible: yes".
REM  findstr /C: is a substring match and the status output also carries an
REM  "endpoint_compatible:" line, so a bare pattern would match that instead and a
REM  server with a stale private protocol would sail through the check.
echo [7/8] Ensuring a herdr server is running ...
set "SRV_RUNNING="
set "SRV_COMPAT="
"%HERDR%" status server 2>nul | findstr /I /C:"status: running" >nul && set "SRV_RUNNING=1"
"%HERDR%" status server 2>nul | findstr /I /C:"private_protocol_compatible: yes" >nul && set "SRV_COMPAT=1"
if defined SRV_RUNNING if defined SRV_COMPAT goto :server_ready

if defined SRV_RUNNING if not defined SRV_COMPAT (
    echo       restarting outdated herdr server ^(protocol mismatch^) ...
    "%HERDR%" server stop >nul 2>nul
)

echo       starting a herdr session ...
start "herdr" "%HERDR%"
set "STARTED_HERDR=1"

REM  Wait (up to ~20s) for the server to accept API calls. "Ready" means both the
REM  server reports running AND `pane list` returns a pane, i.e. the session is
REM  fully up rather than merely mid-boot.
for /l %%i in (1,1,20) do (
    "%HERDR%" status server 2>nul | findstr /I /C:"status: running" >nul
    if not errorlevel 1 (
        "%HERDR%" pane list 2>nul | findstr /I /C:"pane_id" >nul
        if not errorlevel 1 goto :server_ready
    )
    timeout /t 1 /nobreak >nul 2>&1
)
set "ERRMSG=herdr did not become ready in time."
goto :die


REM -----------------------------------------------------------------------------
REM  [8/8]  Launch Claude as a tracked pane inside herdr
REM -----------------------------------------------------------------------------
:server_ready
echo [8/8] Launching Claude in herdr ...

REM  Choose a friendly, incrementing tab label ("Claude", "Claude 2", ...) by
REM  counting the claude agents herdr already tracks. The agent itself is
REM  identified by detection (herdr's integration hook), not by this label, so the
REM  label is display-only. PowerShell parses herdr's JSON API output for the count.
REM  Every value handed to PowerShell here and below is read from the environment
REM  ($env:HERDR, $env:REPO_DIR, ...) rather than pasted into a quoted string, so a
REM  path or label containing an apostrophe cannot end the string early.
set "CLAUDE_COUNT=0"
for /f "usebackq delims=" %%N in (`powershell -NoProfile -Command "@((& $env:HERDR agent list | ConvertFrom-Json).result.agents | Where-Object { $_.agent -eq 'claude' }).Count"`) do set "CLAUDE_COUNT=%%N"
set /a LABEL_N=CLAUDE_COUNT+1
REM  Put the containing folder's name in the tab caption so Claude tabs opened on
REM  different checkouts/folders are easy to tell apart. %%~nxI is the last path
REM  component of REPO_DIR (the tab's --cwd), i.e. the folder name.
for %%I in ("%REPO_DIR%") do set "REPO_NAME=%%~nxI"
if "%LABEL_N%"=="1" (set "AGENT_LABEL=Claude - %REPO_NAME%") else (set "AGENT_LABEL=Claude %LABEL_N% - %REPO_NAME%")

REM  Create the pane that will host Claude. Newer herdr (protocol 17+) redesigned
REM  the launch flow: `agent start` now attaches to an EXISTING pane by id, and the
REM  cwd/env options moved onto pane/tab creation. So we create a labelled tab
REM  anchored to the repo (with CLAUDE_MODEL forwarded into its environment) and
REM  read the new pane's id out of the JSON response.
REM
REM  The tab goes into the dedicated herdr workspace for this repo ("Surl"). If
REM  there is none yet it is created, and its own first tab is relabelled and used
REM  for Claude, so no empty tab is left behind. The workspace is then focused so
REM  Claude is on screen.
set "PANE_ID="
for /f "usebackq delims=" %%P in (`powershell -NoProfile -Command "$h=$env:HERDR; $m='CLAUDE_MODEL='+$env:CLAUDE_MODEL; $w=@((& $h workspace list | ConvertFrom-Json).result.workspaces | Where-Object { $_.label -eq $env:HERDR_WORKSPACE_LABEL })[0]; if ($w) { $r=(& $h tab create --workspace $w.workspace_id --cwd $env:REPO_DIR --env $m --label $env:AGENT_LABEL --focus | ConvertFrom-Json).result.root_pane } else { $r=(& $h workspace create --cwd $env:REPO_DIR --env $m --label $env:HERDR_WORKSPACE_LABEL --focus | ConvertFrom-Json).result.root_pane; & $h tab rename $r.tab_id $env:AGENT_LABEL | Out-Null }; & $h workspace focus $r.workspace_id | Out-Null; $r.pane_id"`) do set "PANE_ID=%%P"
if not defined PANE_ID (
    set "ERRMSG=herdr could not create a pane for Claude."
    goto :die
)

REM  Start Claude by TYPING its command into the pane's shell. We deliberately do
REM  not use `agent start --kind claude`: on Windows that spawns the agent via
REM  PowerShell's Start-Process, which cannot execute the npm `claude.cmd` shim
REM  ("%1 is not a valid Win32 application"). Typing the command runs Claude through
REM  the shell exactly as a human would, and herdr's integration hook then detects
REM  it and tracks the pane. These are the flags the old RunClaude.cmd used, now
REM  inlined so no companion file is needed.
REM
REM  wait-output first blocks until the pane's shell prints a prompt (a ">"), so we
REM  do not fire keystrokes into a shell that has not finished starting.
REM
REM  The command is typed with its extension: a bare "claude" makes PowerShell pick
REM  npm's claude.ps1, which a new Windows machine's execution policy refuses to run.
set "CLAUDE_COMMAND="
for /f "delims=" %%C in ('where claude') do if not defined CLAUDE_COMMAND (
    if /I "%%~xC"==".exe" set "CLAUDE_COMMAND=%%~nxC"
    if /I "%%~xC"==".cmd" set "CLAUDE_COMMAND=%%~nxC"
)
if not defined CLAUDE_COMMAND set "CLAUDE_COMMAND=claude"
REM  Give Claude the repo's sibling folders too: every "<repo folder>.*" beside it, such
REM  as Surl.lanes and Surl.logs beside Surl. Windows matches "Surl.*" to "Surl" itself as
REM  well, so the repo is skipped by name. The paths are relative to the pane's folder, the
REM  repo, and \" is a quote that survives into the typed command.
set "SIBLING_DIR_FLAGS="
for /d %%D in ("%REPO_DIR%\..\%REPO_NAME%.*") do if /I not "%%~nxD"=="%REPO_NAME%" (
    echo       also giving Claude access to %%~nxD
    set "SIBLING_DIR_FLAGS=!SIBLING_DIR_FLAGS! --add-dir \"../%%~nxD\""
)
"%HERDR%" pane wait-output "%PANE_ID%" --match ">" --timeout 15000 >nul 2>nul
"%HERDR%" pane send-text "%PANE_ID%" "%CLAUDE_COMMAND% --model %CLAUDE_MODEL% --dangerously-skip-permissions --verbose%SIBLING_DIR_FLAGS%"
"%HERDR%" pane send-keys "%PANE_ID%" Enter
if errorlevel 1 (
    set "ERRMSG=herdr could not launch Claude in the pane."
    goto :die
)


REM -----------------------------------------------------------------------------
REM  Done -- attach this console to the herd, unless we opened a new window for it
REM -----------------------------------------------------------------------------
REM  If we started the server ourselves it came up in its own new window, so there
REM  is nothing to attach here -- just point the user at that window and exit. If a
REM  server was already running, we attach this console to it so Claude is right in
REM  front of the user (detach later with the herdr prefix, Ctrl+B then d).
if defined STARTED_HERDR (
    echo.
    echo %AGENT_LABEL% is running in the new herdr window - switch to it.
    endlocal
    exit /b 0
)
echo.
echo Attaching to the herd ^(detach with the herdr prefix, Ctrl+B then d^) ...
"%HERDR%"
endlocal
exit /b 0


REM -----------------------------------------------------------------------------
REM  Fatal-error handler (reached only via "goto :die" with ERRMSG set)
REM -----------------------------------------------------------------------------
:die
echo.
echo ERROR: %ERRMSG%
echo.
pause
endlocal
exit /b 1


REM -----------------------------------------------------------------------------
REM  :ensure_integration <name>  --  guarantee `herdr integration install <name>`
REM  has run. Skips the install ONLY when `integration status` explicitly reports
REM  that hook as present; every other outcome (not installed, unknown, unreadable
REM  status) falls through to the install, which herdr treats as idempotent.
REM
REM  herdr words a present hook as "<name>: current (vN)" and only says "installed"
REM  in older builds, so we accept BOTH spellings -- findstr treats several /C:
REM  patterns as an OR. Each regex is "<name>:" + optional spaces + the word, so the
REM  "<name>: not installed" line does NOT satisfy it (the "not" breaks the match).
REM -----------------------------------------------------------------------------
:ensure_integration
"%HERDR%" integration status 2>nul | findstr /I /R /C:"%~1: *current" /C:"%~1: *installed" >nul
if not errorlevel 1 (
    echo       herdr %~1 integration already installed
    goto :eof
)
echo       installing herdr %~1 integration hook ...
REM  herdr refuses while the tool's settings folder is missing, and the tool itself only
REM  creates that folder on its first run.
if not exist "%USERPROFILE%\.%~1" mkdir "%USERPROFILE%\.%~1"
"%HERDR%" integration install %~1
goto :eof

REM -----------------------------------------------------------------------------
REM  :locate_node  --  set NPM, NODE_VERSION and NODE_DIR (with a trailing
REM  backslash) from the first node on PATH; leave all three blank unless both node
REM  and npm actually run.
REM -----------------------------------------------------------------------------
:locate_node
set "NPM="
set "NODE_VERSION="
set "NODE_DIR="
where node >nul 2>nul || goto :eof
where npm >nul 2>nul || goto :eof
for /f "delims=" %%V in ('node --version 2^>nul') do set "NODE_VERSION=%%V"
if not defined NODE_VERSION goto :eof
call npm --version >nul 2>nul
if errorlevel 1 goto :eof
for /f "delims=" %%D in ('where node') do if not defined NODE_DIR set "NODE_DIR=%%~dpD"
set "NPM=npm"
goto :eof


REM -----------------------------------------------------------------------------
REM  :ensure_npm_package <package> <command> <allowed scripts> [update]
REM  Installs a global npm package with every library it depends on, when <command> does
REM  not run or a library the package asks for is missing. With "update" it also
REM  installs when npm has a newer version. Returns errorlevel 0 when <command> runs
REM  afterwards, so a failed update does not stop the launch.
REM
REM  <allowed scripts> names the packages whose install scripts must run: npm 12 blocks
REM  all others, and Claude Code does not start without its own. The other flags undo a
REM  user's .npmrc that leaves out install scripts or the per-platform binaries.
REM
REM  Always call npm unquoted. `call "npm"` makes npm.cmd look for its own files in the
REM  current directory, and it fails with "Cannot find module".
REM -----------------------------------------------------------------------------
:ensure_npm_package
call %~2 --version <nul >nul 2>nul
if errorlevel 1 goto :install_npm_package
npm ls -g --all 2>&1 | findstr /R /C:"missing:.*required by %~1@" >nul
if not errorlevel 1 goto :install_npm_package
if "%~4"=="" exit /b 0
npm outdated -g %~1 2>nul | findstr /L /C:"%~1" >nul
if errorlevel 1 (
    echo       no update found for %~1
    exit /b 0
)
:install_npm_package
echo       installing %~1 and its libraries via npm ...
call npm install -g "%~1@latest" "--allow-scripts=%~3" --include=optional --ignore-scripts=false --no-audit --no-fund --no-update-notifier
call %~2 --version <nul >nul 2>nul
if errorlevel 1 exit /b 1
exit /b 0


REM -----------------------------------------------------------------------------
REM  :winget_install <id>  --  install or upgrade a package with winget, giving up after
REM  10 minutes so a stalled winget cannot hang the launch. The caller checks the
REM  result itself.
REM -----------------------------------------------------------------------------
:winget_install
powershell -NoProfile -Command "$p = Start-Process winget -ArgumentList 'install -e --id %~1 --source winget --silent --disable-interactivity --accept-package-agreements --accept-source-agreements' -NoNewWindow -PassThru; if (-not $p.WaitForExit(600000)) { $p.Kill(); Write-Host '      winget did not finish in 10 minutes' }"
goto :eof


REM -----------------------------------------------------------------------------
REM  :portable_git  --  unpack the newest official PortableGit into GIT_PORTABLE_DIR
REM  after its SHA-256 matches the one GitHub publishes for it.
REM -----------------------------------------------------------------------------
:portable_git
echo       downloading PortableGit from GitHub ...
powershell -NoProfile -Command "$ErrorActionPreference='Stop'; $ProgressPreference='SilentlyContinue'; [Net.ServicePointManager]::SecurityProtocol='Tls12'; $d=$env:GIT_PORTABLE_DIR; $new=$d+'.new'; try { $arch = if (($env:PROCESSOR_ARCHITECTURE, $env:PROCESSOR_ARCHITEW6432) -contains 'ARM64') { 'arm64' } else { '64-bit' }; $a=@((Invoke-RestMethod https://api.github.com/repos/git-for-windows/git/releases/latest -UseBasicParsing).assets | Where-Object { $_.name -like ('PortableGit-*-'+$arch+'.7z.exe') })[0]; if (-not $a) { throw 'the latest release has no PortableGit for this machine' }; if (Test-Path $new) { Remove-Item $new -Recurse -Force }; New-Item -ItemType Directory $new | Out-Null; $z=Join-Path $new 'git.exe'; Invoke-WebRequest $a.browser_download_url -OutFile $z -UseBasicParsing; $f=[IO.File]::OpenRead($z); try { $hash=[BitConverter]::ToString([Security.Cryptography.SHA256]::Create().ComputeHash($f)).Replace('-','') } finally { $f.Dispose() }; if (('sha256:'+$hash) -ne $a.digest) { throw 'the download does not match its published SHA-256' }; $x=Join-Path $new 'out'; $p=Start-Process $z -ArgumentList ('-y -o'+[char]34+$x+[char]34) -PassThru -Wait; if (-not (Test-Path (Join-Path $x 'cmd\git.exe'))) { throw ('unpacking failed with exit code '+$p.ExitCode) }; if (Test-Path $d) { Remove-Item $d -Recurse -Force }; Move-Item $x $d } catch { Write-Host ('      PortableGit download failed: '+$_.Exception.Message); exit 1 } finally { Remove-Item $new -Recurse -Force -ErrorAction SilentlyContinue }"
if errorlevel 1 goto :eof
call :add_to_user_path "%GIT_PORTABLE_DIR%\cmd"
goto :eof


REM -----------------------------------------------------------------------------
REM  :portable_node  --  unpack the official NODE_LATEST zip into NODE_PORTABLE_DIR,
REM  replacing it only after the SHA-256 matches nodejs.org's SHASUMS256.txt. The
REM  npmrc line is the one the Node MSI writes: it keeps global packages in
REM  %APPDATA%\npm, so they survive a Node update. Hashing and unpacking use .NET, not
REM  Get-FileHash (Windows PowerShell cannot load it when this script is started from
REM  PowerShell 7) or tar.exe (one more program that security software can stall).
REM -----------------------------------------------------------------------------
:portable_node
if not defined NODE_LATEST goto :eof
echo       downloading Node.js %NODE_LATEST% from nodejs.org ...
powershell -NoProfile -Command "$ErrorActionPreference='Stop'; $ProgressPreference='SilentlyContinue'; [Net.ServicePointManager]::SecurityProtocol='Tls12'; $d=$env:NODE_PORTABLE_DIR; $new=$d+'.new'; try { $arch = if (($env:PROCESSOR_ARCHITECTURE, $env:PROCESSOR_ARCHITEW6432) -contains 'ARM64') { 'arm64' } else { 'x64' }; $n='node-'+$env:NODE_LATEST+'-win-'+$arch; $u='https://nodejs.org/dist/'+$env:NODE_LATEST+'/'; if (Test-Path $new) { Remove-Item $new -Recurse -Force }; New-Item -ItemType Directory $new | Out-Null; $z=Join-Path $new 'node.zip'; $s=Join-Path $new 'sums.txt'; Invoke-WebRequest ($u+$n+'.zip') -OutFile $z -UseBasicParsing; Invoke-WebRequest ($u+'SHASUMS256.txt') -OutFile $s -UseBasicParsing; $f=[IO.File]::OpenRead($z); try { $hash=[BitConverter]::ToString([Security.Cryptography.SHA256]::Create().ComputeHash($f)).Replace('-','') } finally { $f.Dispose() }; $line=@(Get-Content $s | Where-Object { $_.EndsWith(' '+$n+'.zip') }); if ($line.Count -ne 1 -or $hash -ne $line[0].Split(' ')[0]) { throw 'the download does not match its published SHA-256' }; Add-Type -AssemblyName System.IO.Compression.FileSystem; [IO.Compression.ZipFile]::ExtractToDirectory($z,$new); $x=Join-Path $new $n; Set-Content (Join-Path $x 'node_modules\npm\npmrc') 'prefix=${APPDATA}\npm' -Encoding ASCII; if (Test-Path $d) { Remove-Item $d -Recurse -Force }; Move-Item $x $d } catch { Write-Host ('      Node.js download failed: '+$_.Exception.Message); exit 1 } finally { Remove-Item $new -Recurse -Force -ErrorAction SilentlyContinue }"
if errorlevel 1 goto :eof
call :add_to_user_path "%NODE_PORTABLE_DIR%"
call :add_to_user_path "%APPDATA%\npm"
goto :eof


REM -----------------------------------------------------------------------------
REM  :locate_dotnet  --  set DOTNET_VERSION to the SDK that satisfies the repo's
REM  global.json, or leave it blank. When the first dotnet on PATH has none, the copy in
REM  DOTNET_PORTABLE_DIR is put ahead of it: each dotnet.exe sees only its own SDKs.
REM  DOTNET_ROOT lets programs built here find that copy's runtime.
REM -----------------------------------------------------------------------------
:locate_dotnet
call :read_dotnet_version
if defined DOTNET_VERSION goto :eof
if not exist "%DOTNET_PORTABLE_DIR%\dotnet.exe" goto :eof
set "PATH=%DOTNET_PORTABLE_DIR%;%PATH%"
set "DOTNET_ROOT=%DOTNET_PORTABLE_DIR%"
call :read_dotnet_version
goto :eof

:read_dotnet_version
set "DOTNET_VERSION="
pushd "%REPO_DIR%"
dotnet --version >nul 2>nul
if not errorlevel 1 for /f "delims=" %%V in ('dotnet --version 2^>nul') do set "DOTNET_VERSION=%%V"
popd
goto :eof


REM -----------------------------------------------------------------------------
REM  :portable_dotnet  --  install the SDK global.json names into DOTNET_PORTABLE_DIR
REM  with Microsoft's dotnet-install script, and set PATH and DOTNET_ROOT for later
REM  sessions. It unpacks into a new folder that replaces the old one only when the
REM  script succeeds: a half-unpacked SDK answers `dotnet --version` but cannot build.
REM -----------------------------------------------------------------------------
:portable_dotnet
echo       downloading the .NET SDK from Microsoft ...
powershell -NoProfile -ExecutionPolicy Bypass -Command "$ErrorActionPreference='Stop'; $ProgressPreference='SilentlyContinue'; [Net.ServicePointManager]::SecurityProtocol='Tls12'; $d=$env:DOTNET_PORTABLE_DIR; $new=$d+'.new'; $s=Join-Path $env:TEMP ('dotnet-install-'+[guid]::NewGuid()+'.ps1'); try { if (Test-Path $new) { Remove-Item $new -Recurse -Force }; Invoke-WebRequest https://dot.net/v1/dotnet-install.ps1 -OutFile $s -UseBasicParsing; & $s -JSonFile (Join-Path $env:REPO_DIR 'global.json') -InstallDir $new -NoPath; if (Test-Path $d) { Remove-Item $d -Recurse -Force }; Move-Item $new $d } catch { Write-Host ('      .NET SDK download failed: '+$_.Exception.Message); exit 1 } finally { Remove-Item $s, $new -Recurse -Force -ErrorAction SilentlyContinue }"
if errorlevel 1 goto :eof
call :add_to_user_path "%DOTNET_PORTABLE_DIR%"
setx DOTNET_ROOT "%DOTNET_PORTABLE_DIR%" >nul
goto :eof


REM -----------------------------------------------------------------------------
REM  :add_to_user_path <folder>  --  put a folder on the user's PATH for later sessions,
REM  unless it is there already, leaving %variables% in that PATH as written.
REM -----------------------------------------------------------------------------
:add_to_user_path
set "USER_PATH_FOLDER=%~1"
powershell -NoProfile -Command "$k=[Microsoft.Win32.Registry]::CurrentUser.OpenSubKey('Environment',$true); $p=[string]$k.GetValue('Path','','DoNotExpandEnvironmentNames'); $d=$env:USER_PATH_FOLDER; if (($p -split ';' | ForEach-Object { [Environment]::ExpandEnvironmentVariables($_).TrimEnd('\') }) -notcontains $d) { $k.SetValue('Path',($p.TrimEnd(';')+';'+$d).TrimStart(';'),'ExpandString'); [Environment]::SetEnvironmentVariable('SURL_PATH_REFRESH',$null,'User') }"
goto :eof
