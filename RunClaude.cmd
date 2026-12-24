@echo off
setlocal
REM  First bring this checkout up to date from GitHub, then start this file again, because the update may have
REM  replaced it and cmd reads a batch file as it runs. The block is read whole, so replacing the file is safe.
if not defined SURL_CHECKOUT_UPDATED (
    set "SURL_CHECKOUT_UPDATED=1"
    if exist "%~dp0.claude\hooks\update-checkout.ps1" powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0.claude\hooks\update-checkout.ps1"
    call "%~f0" %*
    exit /b
)
set "SURL_CHECKOUT_UPDATED="
pushd "%~dp0"
REM Always run the best available coding model. "opus" is a moving alias that Claude
REM Code resolves to the newest Opus release at launch (today: Opus 5.5), so this file
REM does not go stale when a newer model ships. Honour CLAUDE_MODEL if the caller set
REM one (e.g. hrdrClaudeNative.cmd forwards it into the herdr pane), which allows
REM pinning an exact id such as claude-opus-5-5 or claude-sonnet-5.
if not defined CLAUDE_MODEL set "CLAUDE_MODEL=opus"
REM  List the messages from the linked repositories (Messages\README.md). This never stops the launch.
REM  Delayed expansion is off for it, because it would swallow the "!" that makes git run its own shell.
setlocal DisableDelayedExpansion
if exist "Messages\messages.sh" git -c "alias.messages=!sh Messages/messages.sh" messages check
endlocal
call claude --model %CLAUDE_MODEL% --dangerously-skip-permissions --verbose
popd
endlocal
