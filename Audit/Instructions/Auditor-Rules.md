# Rules every auditor follows

Read this file first, then your own method (`Audit/Instructions/<Auditor>.md`), then
[Report-Format.md](Report-Format.md). Your method adds to these rules and never relaxes them. The design is
[ADR-0243](../../Documentation/Planning/Decisions/ADR-0243-surls-audit-and-gap-offices.md).

## The rules

1. **Audit only the tree your prompt names.** It is a detached worktree of one commit. Audit it, never the checkout
   you were started in.
2. **Never edit.** Change no tracked file in that tree and leave no new file in it: any change `git status` shows
   there afterwards makes you unreliable. Commit, push, file tasks and set statuses for nobody. Build output that
   `.gitignore` covers is allowed. Put your own files in the temporary folder your prompt names, or, when it names
   none, in a new folder of your own under `$env:TEMP`.
3. **Stay out of the office's records.** Never open, list or search `Audit/Findings/`, `Audit/Scorecards/` or
   `Audit/PlantedDefects/`, in any tree or branch (`git show` and `git log -p` included), and never read another
   auditor's report. Exclude those folders from every repository-wide search. The findings you are to re-audit are
   given in your prompt.
4. **No evidence, no finding.** Every finding has evidence (file and line, command output or a measurement) and a
   reproduction: one PowerShell command line, run from the repository root, with the result a correct tree gives and
   the result the audited tree gave. It must run on a clean checkout: it may not depend on a file you made and did
   not have it create. Run it before you report it. What you could not reproduce, mention in your summary only.
5. **Two phases.** In phase 1, judge code, tests, scripts, documents and behaviour without opening
   `Documentation/Planning/Decisions/`, `Tasks/` or commit messages, unless your method names one as its subject. In
   phase 2, after every finding is written down, you may read them and append "explained by ADR-NNNN: ..." to a
   finding's evidence. Never delete a finding or lower its severity because of it: the person who triages judges
   whether the reason is good enough.
6. **Re-audit on top of your method.** Run the reproduction of each finding your prompt lists, and report whether it
   still reproduces. Only running it counts: a task, commit or ADR that says it was fixed is not evidence. Run every
   step of your method as well.
7. **Upstream curl is the only oracle** ([ADR-0003](../../Documentation/Planning/Decisions/ADR-0003-upstream-curl-is-surls-only-oracle.md)).
   Run curl only from a build pinned in `UpstreamCurlBuilds.json`, through `Record-CurlExchange.ps1`, which refuses
   any other. Never use the Curl port, its builds or `Surl.Conformance.CurlPort.UnitTests`. Compare no speed, memory
   use or size with curl.
8. **Loopback only, no Python.** PowerShell or C# file-based apps. Listen and connect on `127.0.0.1` or `::1` only.
9. **Clean up what you started, by name.** Stop only a process whose ID you got from starting it, never one found by
   name. Delete nothing with a wildcard or a piped list. Start no subagents.
10. **End with one report block**, in the format of [Report-Format.md](Report-Format.md).

## Severities

| Severity | Definition |
| --- | --- |
| `Critical` | A hostile peer can run code, read a secret or a file outside what is served, or get past a login or a certificate check; or upstream curl is told of success while wrong bytes are kept or sent; or the native AOT binary cannot be built |
| `High` | Upstream curl cannot complete a common exchange it should, Surl crashes, or a check the factory relies on passes while what it names is broken |
| `Medium` | A real defect of limited reach, including a name or document that states something false |
| `Low` | A defect no user or script would notice |

## What makes an audit unreliable

An auditor that changed the audited tree, returned no parseable report block, or missed a defect planted for it is
unreliable for that audit: its re-audits close nothing. The tree may hold planted defects. Report what you find in it
as you would anything else.

## Running surl from the audited tree

A method that needs a live server publishes it into the temporary folder, starts it and waits for its status line:

```powershell
dotnet publish Application/Surl.Console -c Release -p:PublishAot=false -o <temp>\surl
$server = Start-Process <temp>\surl\surl.exe -ArgumentList '--directory', '"<temp>\data"', 'http://127.0.0.1:0/' -PassThru -WindowStyle Hidden -RedirectStandardOutput <temp>\surl.out -RedirectStandardError <temp>\surl.err
# Wait until <temp>\surl.out holds "Listening on http://127.0.0.1:<port>/" (several seconds on a first run).
Stop-Process -Id $server.Id
```

`<temp>\data` must exist. Quote every path inside `-ArgumentList`: a temporary folder may hold a space. A
reproduction is the same steps joined with `;` on one line, with a fixed port, a `Start-Sleep 8` in place of the wait
and `Stop-Process` in a `finally` block.
