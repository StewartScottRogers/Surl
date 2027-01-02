---
id: BL-3233
title: Measure the protocols gap on every platform in a dispatched CI job
priority: Normal
assignee: Claude
pipeline: direct
depends-on: []
touches: [.github/workflows/ci.yml, Gap/Measurements/protocols.json, Gap/Scorecards, Gap/README.md]
requirement: none
created: 2027-01-01
completed: 2027-01-01
---
# BL-3233 — Measure the protocols gap on every platform in a dispatched CI job

## Goal

`Gap/Measurements/protocols.json` holds a measurement for all six platforms.

## Context

The gap scorecard `Gap/Scorecards/2027-01-01_0428.md` shows `protocols` measured on win-x64 only; `Gap/Tools/Measure-SchemeGap.ps1` measures the platform it runs on, so the other five need CI runners. A workflow that exists only on a branch cannot be dispatched, so add the job to `ci.yml`, run only on `workflow_dispatch`, and dispatch it with `.claude/skills/task-board/dispatch-workflow.ps1`. All sessions share one GitHub API limit: ask about a run no more than once every 10 minutes.

## Acceptance criteria

- [x] A dispatched run measures the schemes on all six platforms and uploads each result.
- [x] `Gap/Measurements/protocols.json` has an entry for each of the six platforms, with the commit and date measured.
- [x] A scorecard from `Gap/RunGapAnalysis.ps1 -SkipMeasurement` shows no `protocols` row as not measured.

## Notes

- 2027-01-01: the patch below is now on `factory/phase-1` (commit 55758a0ee) and was dispatched as run
  53148473866; do not apply or dispatch it again. The two bullets after this one and the patch are history;
  "When the run completes" is what remains.
- The `protocols_gap` input and `protocols-gap` job are written and verified (whole build clean, 109 test
  projects passed, format clean; the job's two commands run on win-x64 measured every scheme as match or
  excluded). They are not on GitHub as files: the push was refused, "refusing to allow an OAuth App to create
  or update workflow `.github/workflows/ci.yml` without `workflow` scope". `gh auth status` on that computer
  listed `gist`, `read:org` and `repo` only. No run was dispatched.
- To apply: save the block below, without its fence lines, as a file and `git apply` it. It holds the `ci.yml`
  change and the `Gap/README.md` paragraph that describes it.
- After landing, dispatch once: `dispatch-workflow.ps1 -Id BL-3233 -Workflow ci -Ref factory/phase-1
  -WorkflowInput protocols_gap=true`, then park with `Waiting for run:<id> (ci)`.
- When the run completes: `gh run download <id> -D <new empty folder>`, copy the platform entry of each
  `protocols-gap-<platform>` artifact's `protocols.json` into `Gap/Measurements/protocols.json` (all six, so
  they share one commit), keeping its format (LF, no BOM), then run
  `pwsh -NoProfile -File Gap/RunGapAnalysis.ps1 -SkipMeasurement` and commit the scorecard and `history.json`.

````diff
diff --git a/.github/workflows/ci.yml b/.github/workflows/ci.yml
index 02528be83..278d1e8cb 100644
--- a/.github/workflows/ci.yml
+++ b/.github/workflows/ci.yml
@@ -34,12 +34,19 @@ on:
           skip every other job.
         type: boolean
         default: false
+      protocols_gap:
+        description: >-
+          BL-3233: run only the protocols-gap job (build surl on a runner of each of the six platforms, run
+          Gap/Tools/Measure-SchemeGap.ps1 against it and upload the result) and skip every other job.
+        type: boolean
+        default: false
 
 permissions:
   contents: read
 
 concurrency:
-  group: ci-${{ github.ref }}
+  # A protocols_gap dispatch has its own group, so it neither cancels a CI run of the ref nor is cancelled by one.
+  group: ci-${{ github.ref }}${{ inputs.protocols_gap && '-protocols-gap' || '' }}
   cancel-in-progress: true
 
 # A slow runner can take more than the default 90 seconds to start a test host, which loses that
@@ -54,7 +61,7 @@ jobs:
   # attempt number (clamped to 20); Windows still runs once.
   plan-test-matrix:
     name: Plan the test matrix
-    if: ${{ !inputs.native_symbols && !inputs.debug_session }}
+    if: ${{ !inputs.native_symbols && !inputs.debug_session && !inputs.protocols_gap }}
     runs-on: ubuntu-latest
     outputs:
       matrix: ${{ steps.plan.outputs.matrix }}
@@ -189,7 +196,7 @@ jobs:
   # is installed. The suite has 20 minutes of the job's 30.
   upstream-test-cases:
     name: Upstream test cases (${{ matrix.os }})
-    if: ${{ !inputs.native_symbols && !inputs.debug_session }}
+    if: ${{ !inputs.native_symbols && !inputs.debug_session && !inputs.protocols_gap }}
     strategy:
       fail-fast: false
       matrix:
@@ -251,7 +258,7 @@ jobs:
   # verbosity is detailed so a passing test's TestContext lines reach the log.
   vm-socket-integration:
     name: VM socket integration tests (ubuntu-latest)
-    if: ${{ !inputs.native_symbols && !inputs.debug_session }}
+    if: ${{ !inputs.native_symbols && !inputs.debug_session && !inputs.protocols_gap }}
     runs-on: ubuntu-latest
     timeout-minutes: 20
     steps:
@@ -471,4 +478,61 @@ jobs:
         run: |
           extra=""
           if [ "$REQUIRE" = "true" ]; then extra="-RequireDebugger"; fi
-          pwsh -NoProfile -File ./Test-AotConsumer.ps1 -PackageDirectory artifacts/pack -Version 0.0.0-consumer -RuntimeIdentifier "$RID" $extra
\ No newline at end of file
+          pwsh -NoProfile -File ./Test-AotConsumer.ps1 -PackageDirectory artifacts/pack -Version 0.0.0-consumer -RuntimeIdentifier "$RID" $extra
+
+  # BL-3233: dispatched with protocols_gap=true only. Measures on each of the six platforms which of pinned upstream
+  # curl's URL schemes a built surl listens for (ADR-0243). It runs no curl. Each leg uploads a protocols.json holding
+  # its own platform's entry, for Gap/Measurements/protocols.json; nothing is committed here.
+  protocols-gap:
+    name: Protocols gap ${{ matrix.platform }}
+    if: ${{ github.event_name == 'workflow_dispatch' && inputs.protocols_gap }}
+    strategy:
+      fail-fast: false
+      matrix:
+        include:
+          - { platform: win-x64,     runner: windows-latest,   surl: surl.exe }
+          - { platform: win-arm64,   runner: windows-11-arm,   surl: surl.exe }
+          - { platform: linux-x64,   runner: ubuntu-22.04,     surl: surl }
+          - { platform: linux-arm64, runner: ubuntu-22.04-arm, surl: surl }
+          - { platform: osx-x64,     runner: macos-15-intel,   surl: surl }
+          - { platform: osx-arm64,   runner: macos-latest,     surl: surl }
+    runs-on: ${{ matrix.runner }}
+    timeout-minutes: 30
+    steps:
+      - uses: actions/checkout@v7
+
+      - uses: actions/setup-dotnet@v6
+        with:
+          global-json-file: global.json
+
+      - name: Make sure PowerShell 7 is there
+        shell: bash
+        run: |
+          if ! command -v pwsh >/dev/null; then
+            dotnet tool install --global PowerShell
+            echo "$HOME/.dotnet/tools" >> "$GITHUB_PATH"
+          fi
+
+      - name: Build surl
+        shell: bash
+        run: dotnet build Application/Surl.Console -c Release -o surl-build
+
+      - name: Measure the schemes
+        shell: bash
+        run: >-
+          pwsh -NoProfile -File ./Gap/Tools/Measure-SchemeGap.ps1
+          -SurlPath surl-build/${{ matrix.surl }} -OutputPath protocols-gap/protocols.json
+
+      # The script names the platform it ran on; a runner that is not the one the leg says is a failure.
+      - name: Check the measured platform
+        shell: pwsh
+        run: |
+          $measured = @((Get-Content -Raw protocols-gap/protocols.json | ConvertFrom-Json).platforms.PSObject.Properties.Name)
+          if ("$measured" -cne '${{ matrix.platform }}') { throw "Measured '$measured', not ${{ matrix.platform }}." }
+
+      - name: Publish the measurement
+        uses: actions/upload-artifact@v7
+        with:
+          name: protocols-gap-${{ matrix.platform }}
+          path: protocols-gap/protocols.json
+          if-no-files-found: error
\ No newline at end of file
diff --git a/Gap/README.md b/Gap/README.md
index ebfe040b1..7c2139a5f 100644
--- a/Gap/README.md
+++ b/Gap/README.md
@@ -65,6 +65,17 @@ dotnet build Application/Surl.Console -o <folder>
 pwsh -NoProfile -File Gap/Tools/Measure-SchemeGap.ps1 -SurlPath <folder>/surl.exe
 ```
 
+That measures the platform it runs on. For all six there is the `protocols-gap` job of
+[ci.yml](../.github/workflows/ci.yml), which runs only on a dispatch with `protocols_gap=true`, and such a
+dispatch skips the other jobs:
+
+```
+gh workflow run ci --ref <branch> -f protocols_gap=true
+```
+
+Each leg uploads an artifact `protocols-gap-<platform>`, a `protocols.json` with that platform's entry only. Copy
+each entry into `Measurements/protocols.json`; the job commits nothing.
+
 ```
 pwsh -NoProfile -File Gap/Tools/Export-GapDashboardData.ps1 -OutputPath <file>
 pwsh -NoProfile -File Gap/Tools/Test-ExportGapDashboardData.ps1
````

- 2027-01-01: run 53148473866 measured commit 55758a0ee on all six platforms: 26 match, 0 gap, 0 unmeasured, 3 excluded on each. All six entries copied into `Gap/Measurements/protocols.json`; scorecard `Gap/Scorecards/2027-01-01_1914.md`.

## Log

- 2027-01-01: Created.
- 2027-01-01: Backlog -> Doing.
- 2027-01-01: Doing -> Blocked. Stewart: this computer's GitHub sign-in lacks the workflow scope, so the ci.yml change cannot be pushed. Grant it (gh auth refresh -h github.com -s workflow, then gh auth setup-git), then move to Backlog; the patch is in Notes.
- 2027-01-01: Blocked -> Backlog. The gh token now has the workflow scope
- 2027-01-01: Backlog -> Doing.
- 2027-01-01: Doing -> Blocked. Waiting for run:53148473866 (ci)
- 2027-01-01: Blocked -> Backlog. Run 53148473866 completed with success on all six platforms.
- 2027-01-01: Backlog -> Doing.
- 2027-01-01: Doing -> Done. Gap/Measurements/protocols.json holds all six platforms from run 53148473866; the scorecard shows no protocols row as not measured
