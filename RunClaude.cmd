@echo off
REM  Pull this repository's changes first (Messages\README.md), then start this file again, because the
REM  pull may have replaced it. The brackets make cmd read all of it before the pull. It never stops the launch.
if defined MESSAGES_PULLED goto :messages_pulled
setlocal DisableDelayedExpansion
set "MESSAGES_PULLED=1"
where git >nul 2>nul && if exist "%~dp0Messages\messages.sh" (
    git -C "%~dp0." -c "alias.messages=!sh Messages/messages.sh" messages pull
    call "%~f0" %*
    exit /b
)
endlocal
:messages_pulled
set "MESSAGES_PULLED="
setlocal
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
