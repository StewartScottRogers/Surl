# Upstream test-case pass rate

How many of upstream curl's own test cases (tag `curl-8_21_0`, 2,013 cases) Surl passes when it
plays their server half with each platform's pinned **reference** build of curl 8.21.0 as the
client ([ADR-0080](../Planning/Decisions/ADR-0080-how-surl-plays-the-server-half-of-upstream-curls-test-cases.md),
decision 5). This is success criterion 2 of the
[product overview](../Product/Product-Overview.md): stated per release, and it only rises.

- **Runnable** is the cases that ran: every case not skipped. **Pass rate** is passed over runnable.
- **Skipped** counts every skip; the table below it gives each reason (decision 3's, plus
  `server-half-not-composed:<name>` for a server half the suite does not compose yet and
  `unparsable` for a case the parser refuses). A skip is never a pass.
- **test-server-choice** counts the cases excluded because the byte they verify is the upstream
  test server's arbitrary choice, listed in
  [Upstream-Test-Case-Exclusions.md](Upstream-Test-Case-Exclusions.md); they are counted on their
  own so they cannot hide among the skips.
- Beside this file, `upstream-test-cases-passing.<platform>.txt` holds the numbers of the cases
  that pass, one per line. The suite (`UpstreamTestCasesAgainstSurlTests`, `Integration` and
  `UpstreamTestCases`) fails, naming each case and its first differing section, when a listed case
  does not pass; a case that passes but is not listed is written to the test log with the lines to
  add. `UpstreamTestCasePassRateStatementTests`, a fast test, fails when a platform's **Passed**
  below differs from its list's line count, or when a platform's count falls from one releases
  row to the next.
- To raise a platform's count: take the run's `upstream-test-cases-passing.<platform>.txt` (beside
  its results file; CI's `Upstream test cases` job uploads both as the
  `upstream-test-case-results-<platform>` artifact), copy it over the one here, and update that
  platform's row. Removing a number from a list is allowed only together with an exclusions row
  for that case.
- A listed case that skips `debug-build`, `libtest` or `libtest-not-built` in a run that has no
  Debug build or no libtests binary (the release workflow's published-binary job has only the
  reference curl) is not a regression, since the run cannot play it ([ADR-0173](../Planning/Decisions/ADR-0173-a-debug-upstream-curl-8-21-0-build-from-source-for-the-http-2-and-http-3-test-cases-that-need-one.md),
  amendment 1). It stays a skip in the results and is never counted as passed; where the binary
  is present, a skip of a listed case is still a regression.
- A platform not yet run says `not run`. Windows' row comes from a local run, since CI has no
  pinned Windows build (decision 6).

## Current

| Platform | Commit | Date | Reference pin SHA-256 | Total | Runnable | Passed | Failed | Skipped | test-server-choice | Pass rate |
| --- | --- | --- | --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| `win-x64` | `071783f5` | 2026-12-31 | `0E773709C3A44DB47B88B71351D902027682ED87C3BD3821009E454BACCA8778` | 2,013 | 1,233 | 1,233 | 0 | 780 | 34 | 100.0% |
| `linux-x64` | `d6a9b993` | 2026-12-31 | `153CA463957609117D21A848BE29B70691B85F9E5CC9370C7DAA037B839A4E45` | 2,013 | 1,651 | 1,651 | 0 | 362 | 34 | 100.0% |
| `osx-arm64` | `1bff7638` | 2026-12-31 | `04E0E69BCD3BD814EC093551A0447AC14EDEEA9D395B468A2025DCB3F766EEBF` | 2,013 | 1,337 | 1,337 | 0 | 676 | 34 | 100.0% |
| `osx-x64` | `48f645f6` | 2026-12-31 | `D7FF98407835D4D54B6F6AA2164B63956073342E14A354C48166F01D169F4EBA` | 2,013 | 1,337 | 1,337 | 0 | 676 | 34 | 100.0% |
| `linux-arm64` | `48f645f6` | 2026-12-31 | `1CD1DF1734854A9A427EA012E36306980F256C1A03AFED1F1F552D790FF474AE` | 2,013 | 1,339 | 1,339 | 0 | 674 | 34 | 100.0% |
| `win-arm64` | `48f645f6` | 2026-12-31 | `AC672E4AF690B313C58CFB63537783604A7F28BF681CEA55B21F880D55D9736E` | 2,013 | 1,226 | 1,226 | 0 | 787 | 34 | 100.0% |

BL-3225 (2026-12-31) moved `linux-x64` to commit `d6a9b993` from
[CI run 53013578159](https://github.com/StewartScottRogers/Surl/actions/runs/53013578159) (`workflow_dispatch` on
`factory/phase-1`, succeeded), the first with `libssh2` in the Debug build (ADR-0256): 1,651 runnable, 1,651 passed,
none failed, 362 skipped. 582 and 583 newly pass and are in `upstream-test-cases-passing.linux-x64.txt`; no line
removed. No case there skips `protocol-missing`.

BL-3224 (2026-12-31) moved `linux-x64` to commit `925b7cd9` from
[CI run 52972568718](https://github.com/StewartScottRogers/Surl/actions/runs/52972568718) (`workflow_dispatch` on
`factory/phase-1`, succeeded): 1,649 runnable, 1,649 passed, none failed, 364 skipped, the passing list unchanged. No
case there skips `debug-build`: 96 and 558, which the row counted so, have the Debug build's `TrackMemory` (ADR-0245
amendment 1) and skip `no-server-half`, which is 127. The other rows did not move.

BL-3182, BL-3183 and BL-3185 (2026-12-31) moved `osx-x64`, `linux-arm64` and `win-arm64` to commit `48f645f6` from
[release run 52947345088](https://github.com/StewartScottRogers/Surl/actions/runs/52947345088) (a `pull_request` run,
a dry run of `release.yml` against the published binaries, succeeded; it built that commit's merge into `master`,
whose tree is the same). `osx-x64`: 1,337 runnable, 1,337 passed, 676 skipped. `linux-arm64`: 1,339 runnable, 1,339
passed, 674 skipped. `win-arm64`: 1,226 runnable, 1,226 passed, 787 skipped. None failed. 1286 joins each of the three
passing lists and no line is removed. No case there skips `strippart-unsupported` or `unparsable`; cases 758, 1569 and
1570 skip `libtest` and 1614 `unittest`. `precheck` is 3 on `osx-x64` and `win-arm64` (241, 307 and 1083) and 1 on
`linux-arm64` (307), each at its ADR-0252 bound. `no-server-half` is 91 on all three, the three cases with no
server half having left `precheck` (ADR-0252). The other rows had no run.

BL-3183, BL-3185, BL-3186 and BL-3204 (2026-12-31) moved `linux-x64` and `osx-arm64` to commit `1bff7638` from
[CI run 52938475663](https://github.com/StewartScottRogers/Surl/actions/runs/52938475663) (`workflow_dispatch` on
`factory/phase-1`; its `Upstream test cases` jobs passed, and one unit test of its Windows job, outside this
measurement, failed). On `linux-x64`: 1,649 runnable, 1,649 passed, none failed, 364 skipped. 33 cases newly pass and
are in `upstream-test-cases-passing.linux-x64.txt`; no line removed. They are 571 (`rtp:`, BL-3204), 758, 1569 and 1570
(which now parse), 1286 (its sorted-list `<strippart>` line) and 2300 to 2302, 2304 and 2700 to 2723
(`servercmd` `upgrade`). No case there skips `servercmd-unsupported`, `strippart-unsupported` or `unparsable`. On
`osx-arm64`: 1,337 runnable, 1,337 passed, 676 skipped; 1286 joins the passing list and no line is removed. No case
there skips `strippart-unsupported` or `unparsable`. The `win-x64`, `osx-x64`, `linux-arm64` and `win-arm64` rows had
no run.

BL-3182 and BL-3194 to BL-3199 (2026-12-31) moved `linux-x64` and `osx-arm64` to commit `686ee12f` from
[CI run 52921290418](https://github.com/StewartScottRogers/Surl/actions/runs/52921290418) (`workflow_dispatch` on
`factory/phase-1`). On `linux-x64`: 1,616 runnable, 1,616 passed, none failed, 397 skipped. 26 cases newly pass and are
in `upstream-test-cases-passing.linux-x64.txt`; no line removed. They are the 14 that failed in run 52884560699 (439,
503, 505, 574, 575, 576, 753, 766, 1113, 1114, 1509, 1599, 2100 and 3222), the eight RTSP libtest cases 567 to 570,
572, 577, 689 and 3100, and 518, 537, 678 and 1960, which now run after their libtest `check`
([ADR-0252](../Planning/Decisions/ADR-0252-the-precheck-is-answered-where-it-can-be.md)). `precheck` there is 1 (307).
RTSP case 571 skips `servercmd-unsupported:rtp` (BL-3204). On `osx-arm64`: 1,336 runnable, 1,336 passed, 677 skipped,
the passing list unchanged, and `precheck` is 3 (241, 307 and 1083). Case 1286 skips `strippart-unsupported` on both,
since the run's commit is older than its fix. The `win-x64`, `osx-x64`, `linux-arm64` and `win-arm64` rows had no run.

BL-3185 (2026-12-31) moved `win-x64` from a local run with the pinned builds of its changes on top of commit `071783f5`: 1,233 runnable,
1,233 passed, 780 skipped, the passing list unchanged. No case skips `unparsable`: cases 758, 1569, 1570 and 1614 now
parse ([ADR-0254](../Planning/Decisions/ADR-0254-a-part-outside-every-section-is-left-unread-as-upstream-leaves-it.md)),
so 758, 1569 and 1570 skip `libtest` there and 1614 `unittest`. The other rows had no run.

BL-3183 (2026-12-31) moved `win-x64` to commit `d852dbf0` from a local run with the pinned builds: 1,233 runnable,
1,233 passed, 780 skipped. Case 1286 joins the passing list: its sorted-list `<strippart>` line is now applied
([ADR-0080](../Planning/Decisions/ADR-0080-how-surl-plays-the-server-half-of-upstream-curls-test-cases.md),
amendment of 2026-12-31), so `win-x64` has no `strippart-unsupported` skip. The other rows had no run.

BL-3182 (2026-12-30) moved `win-x64` to commit `c93ca6a4` from a local run with the pinned builds (the command below):
1,232 runnable, 1,232 passed, 781 skipped, the passing list unchanged. Cases 1085, 1291 and 2072 list no server and
now skip `no-server-half` instead of `precheck`
([ADR-0252](../Planning/Decisions/ADR-0252-the-precheck-is-answered-where-it-can-be.md)), leaving `precheck` 307, 241
and 1083. No other row had a run.

BL-3169, BL-3175, BL-3177 and BL-3178 (2026-12-30) moved three rows.

- `linux-x64` and `osx-arm64` moved to commit `5436e453` from
  [CI run 52884560699](https://github.com/StewartScottRogers/Surl/actions/runs/52884560699) (`workflow_dispatch` on
  `factory/phase-1`). On `linux-x64`, the first run with ADR-0245, ADR-0247 and ADR-0248: 1,604 runnable, 1,590 passed,
  14 failed, 409 skipped. 85 cases newly pass and are in `upstream-test-cases-passing.linux-x64.txt`; no line removed.
  The pass rate falls from 100.0% to 99.1% because cases that were skipped now run, not because a passing case
  regressed. The 14 that fail are recorded, never excluded: 439 and 3222 (BL-3194), 503 and 1509 (BL-3195), 574, 575,
  576, 1113 and 1114 (BL-3196), 505, 766 and 1599 (BL-3197), 753 and 2100 (BL-3198). `server-half-not-composed:rtsp`
  (8, BL-3199) and `protocol-missing:sftp` (2) are cases that used to skip `libtest`. On `osx-arm64`: 1,336 runnable,
  1,336 passed, 677 skipped, and the passing list is unchanged. Its skip reasons had added up to 697 because
  `no-server-half`, `postcheck` and `precheck` were left from an earlier runner (BL-3169).
- `win-x64` moved to commit `7d433689` from a local run with the pinned builds
  (`dotnet test -c Release Conformance/Surl.Conformance.UpstreamTestCases.UnitTests --filter
  "TestCategory=Integration&TestCategory=UpstreamTestCases"`): 1,232 runnable, 1,232 passed, 781 skipped. 27 cases
  newly pass with the pinned static build (ADR-0247) and are in `upstream-test-cases-passing.win-x64.txt`; no line
  removed.

The `osx-x64`, `linux-arm64` and `win-arm64` rows had no run and are unchanged.

BL-3031 (2026-12-26) added the `linux-arm64` and `win-arm64` rows and passing lists from the release workflow's
conformance jobs in [CI run 52032447083](https://github.com/StewartScottRogers/Surl/actions/runs/52032447083) (release
`v0.4.0-preview.36`, commit `e8c3fc95`), whose results files are identical to those of
[CI run 52025704593](https://github.com/StewartScottRogers/Surl/actions/runs/52025704593) (dry run of `5a2ee652`):
1,338 passed and 675 skipped on `linux-arm64`, 1,225 passed and 788 skipped on `win-arm64`. Neither runner has a Debug
build or libtests binary, so those cases skip as `debug-build` and `libtest`. The releases rows of
both platforms start with `preview.37`: the list and row were added after `preview.36`.

BL-3028 (2026-12-26) added the `osx-x64` row and `upstream-test-cases-passing.osx-x64.txt` from
[CI run 52016721896](https://github.com/StewartScottRogers/Surl/actions/runs/52016721896), the release workflow's
`Conformance against the published osx-x64` job on commit `af88bd80`: 1,336 runnable, 1,336 passed, 677 skipped. Its
list is the same as `osx-arm64`'s. No release published before it has an `osx-x64` row, because no run of those
releases measured the platform.

BL-2368 (2026-12-04) moved Linux to commit `48cba9ef` from [CI run 47381510421](https://github.com/StewartScottRogers/Surl/actions/runs/47381510421). Case 1533 now passes because of BL-2362 (the unread body of a 401-answered upload no longer glues to the next head's method), so it is added to `upstream-test-cases-passing.linux-x64.txt` (1,505 passed, none failed); no line removed. The pass rate is 100.0% on Linux (1,505 of 1,505). `win-x64` and `osx-arm64` rows are unchanged.

BL-2362 (2026-12-03) moved Linux and macOS to commit `ef451595` from [CI run 47219453113](https://github.com/StewartScottRogers/Surl/actions/runs/47219453113), the first run with BL-2363's SETSTAT answer. Case 614 now passes on both and is added to `upstream-test-cases-passing.linux-x64.txt` (1,504 passed) and `upstream-test-cases-passing.osx-arm64.txt` (1,336 passed, none failed); no line removed. On Linux 1533 still fails `timeout` (BL-2362: curl stops at 60 s on the fourth request, which reuses connection #2; the server half is shown by unit tests to answer those bytes, so the cause is not found). The pass rate is 99.9% on Linux (1,504 of 1,505) and 100.0% on macOS. `win-x64` is unchanged.

BL-2361 (2026-12-03) moved macOS to commit `dc1815eb` from [CI run 47207808993](https://github.com/StewartScottRogers/Surl/actions/runs/47207808993), the same run as the Linux row. 19 cases newly pass and are in `upstream-test-cases-passing.osx-arm64.txt` (1,335 passed; no line removed). 1 fails: 614 (`data`; SFTP SETSTAT answered `OP_UNSUPPORTED`, BL-2363). 1533 is skipped on macOS (`libtest`). The pass rate is 99.9% (1,335 of 1,336 runnable). `win-x64` and `linux-x64` rows are unchanged.

BL-2359 and BL-2360 (2026-12-03) moved Linux to commit `dc1815eb` from [CI run 47207808993](https://github.com/StewartScottRogers/Surl/actions/runs/47207808993), the first Linux run with both stage 2 runner fixes: `ChecksReplyDataAgainstStandardOutput` (a `<tool>` case writes no `--output` file, so its `<data>` is compared with the libtest's standard output; BL-2359) and `CURL_TESTNUM` set per case (BL-2360). 89 cases newly pass and are in `upstream-test-cases-passing.linux-x64.txt` (1,503 passed; no line removed), among them every one of the 64 empty-stdout cases of BL-2359 and cases 545, 556, 584, 643 and 1571 to 1581. 2 fail: 614 (`data`; the run predates BL-2363's SETSTAT answer, so it should pass in the next run) and 1533 (`timeout`; BL-2362). The pass rate rises from 94.5% to 99.9% (1,503 of 1,505 runnable). `precheck` falls from 12 to 7 and `postcheck` from 9 to 6 on `linux-x64` from the newer runner. `win-x64` and `osx-arm64` rows are unchanged.

BL-2343 (2026-12-03) moved Windows to commit `1ffe549f` from a local run with the pinned reference curl 8.21.0, the first Windows run with the precheck and postcheck one-liners played (BL-2341, BL-2342). Of the 22 cases they unlocked, 19 pass and are added to `upstream-test-cases-passing.win-x64.txt` (1,204 passed; no line removed): 8, 608, 610, 611, 612, 613, 615, 624, 625, 627, 638, 639, 762, 1082, 1443, 1444, 1446, 1583 and 1683. 614 fails `data` (curl exit 21: the SFTP server answers SETSTAT with `OP_UNSUPPORTED`; follow-up BL-2363), and 241 and 1083 skip `precheck` because `ip6-localhost` does not resolve on this machine. `precheck` falls from 19 to 6 and `postcheck` from 14 to 6 on `win-x64`; `no-server-half` rises from 87 to 88 (one case that used to stop at a precheck now has no server half). The pass rate is 99.9% (1,204 of 1,205 runnable). Linux and macOS rows are unchanged and come from the next CI run.

BL-2363 (2026-12-03) fixed case 614 on Windows: the SFTP server now answers a SETSTAT that holds only PERMISSIONS with OK, and marks the file read-only when the mode leaves the owner no write bit (ADR-0054 amendment 3). A local Windows run with reference curl 8.21.0 passes 614, which joins `upstream-test-cases-passing.win-x64.txt` (1,205 passed, no line removed), so the `win-x64` row reads 1,205 of 1,205 runnable (100.0%). The commit column keeps `1ffe549f` until the next recorded run.

BL-2339 (2026-12-03) moved Linux to commit `87e7024b` from [CI run 47197043457](https://github.com/StewartScottRogers/Surl/actions/runs/47197043457), the first Linux run with ADR-0174 stage 2 admitted (BL-2338: 231 HTTP and HTTPS libtest cases). 88 cases newly pass and are in `upstream-test-cases-passing.linux-x64.txt` (1,414 passed; no line removed). 83 fail, each recorded with its reason and never excluded (ADR-0174 decision 6): 66 `data`, 11 `protocol`, 3 `stdout`, 2 `errorcode` and 1 `timeout` (1533). The pass rate falls from 100.0% to 94.5% because stage 2 turned 231 `libtest` skips into runs (`libtest` falls from 346 to 116 on `linux-x64`), not because a passing case regressed. Cases 613 and 614 fail `data` on Linux and are not libtest cases (BL-2331 and BL-2334 cover their read-only listing). Follow-up tasks BL-2359 to BL-2362 group the rest by cause. `servercmd-unsupported` (27, `upgrade`) and the changes in `precheck`, `postcheck` and `no-server-half` come from the newer runner, not from stage 2. `win-x64` and `osx-arm64` rows are unchanged.

BL-1317 (2026-11-16) moved Linux to commit `6023b4b3` from [CI run 43979679184](https://github.com/StewartScottRogers/Surl/actions/runs/43979679184), the first Linux run with the Debug build BL-1311 selects: 2400, 2406, 358 and 359 pass; 2401 and 2501 differ in the `Via` header nghttpx adds (BL-1321); 2402, 2404 and 2502 record nothing (BL-1322); 2407 has curl exit 6 (BL-1323). No case that passed before fails. macOS keeps its row until its Debug build runs.

BL-1321 (2026-11-16) made the gateway's forwarded request carry the `Via` nghttpx writes (`2 nghttpx` for HTTP/2, `3 nghttpx` for HTTP/3, the case 2401 and 2501 `<protocol>` bytes) and dropped `X-Forwarded-Proto` from the HTTP/3 request (case 2501 shows none). 2401 and 2501 are in the `linux-x64` passing list from the unit tests that replay those bytes; the Linux row counts them as passing (1,322 of 1,326) until the next CI run measures them.

BL-1325 (2026-11-16) moved Linux to commit `0cd51f95` from [CI run 44002670831](https://github.com/StewartScottRogers/Surl/actions/runs/44002670831), the first Linux run with the BL-1322 fix (`2df5bfc9f`): 2402, 2404 and 2502 now pass and are in `upstream-test-cases-passing.linux-x64.txt` (1,325 passed). Only 2407 still fails on Linux, and it no longer has curl exit 6 (BL-1323): the run records `test2407 fail timeout`.

BL-1333 (2026-11-16) looked for the cause of that timeout. Case 2407 runs `lib2405` (`curl_multi_waitfds` over HTTP/2) and the runner stops it at its timeout, but the results artifact keeps only the verdict, not the stdout and stderr the client wrote before it was stopped, so the cause is not yet known and is not known to be a Surl defect. BL-1334 made the artifact carry that output.

BL-1335 (2026-11-16) read the `test2407` block of `upstream-test-case-timeout-output.linux-x64.txt` from [CI run 44009482486](https://github.com/StewartScottRogers/Surl/actions/runs/44009482486). Cause: a Surl defect in the `http/2` gateway half. `lib2405` opens two connections to the gateway's plaintext port; each sends `GET /2407` with `Upgrade: h2c`, each is answered `101 Switching Protocols`, and curl logs `Received 101, Switching to HTTP/2` and `Copied HTTP/2 data in stream buffer ... len=21` (the server's SETTINGS frames). Then no response to stream 1 arrives: stdout is 0 bytes and the runner stops curl at 60 s. The upgraded connections therefore never write HEADERS and DATA for stream 1 (`Http2GatewayCleartextUpgrade`, `Http2ConnectionServer.ServeUpgradedAsync`, `Http2GatewayStreamForwarder`). BL-1336 fixes it.
BL-1326 (2026-11-17) moved Linux to commit `4ac7b2c7` from [CI run 44068385591](https://github.com/StewartScottRogers/Surl/actions/runs/44068385591), the first Linux run with the BL-1336 fix (`b2ff44414`): 2407 passes and is in `upstream-test-cases-passing.linux-x64.txt` (1,326 passed, none failed).

[ADR-0245](../Planning/Decisions/ADR-0245-every-debug-case-runs-with-the-debug-build-where-one-is-pinned.md)
(BL-3175) makes the `linux-x64` run play every case listing `Debug` with the Debug build, not only
the six named below. Cases 96 and 558 need `TrackMemory`, which the Debug build has (BL-3192, ADR-0245
amendment 1): they skip `no-server-half` there, as measured by BL-3224.

[ADR-0248](../Planning/Decisions/ADR-0248-every-libtest-case-runs-where-the-libtests-binary-is-pinned.md)
(BL-3178) makes the `linux-x64` run play every libtest case, not only those whose servers are
`http` and `https`, so no case there skips `libtest`.

[ADR-0173](../Planning/Decisions/ADR-0173-a-debug-upstream-curl-8-21-0-build-from-source-for-the-http-2-and-http-3-test-cases-that-need-one.md)
(BL-1312) is why `debug-build` falls from 50 to 44 on `linux-x64`: the Linux job builds a Debug curl
and the suite plays the six cases that need it (2400, 2401, 2406, 2501, 358 and 359) with that
build. Windows and macOS stay at 50 because neither has a reproducible Debug build (Docker Desktop
yields Linux binaries, and there is no macOS runner for one), so their rows and counts do not move.
The four libtest cases (2402, 2404, 2407 and 2502) were skipped under ADR-0173's own build, which
has no libtest program; ADR-0174 (BL-1313) added the runner for `<tool>` programs and BL-1316 its
code. Since the Linux run at `6023b4b3` they run there with the Debug libtests binary and no longer
count under `libtest` or `debug-build` on `linux-x64`. In that run all four failed and were recorded
as failures with their reasons, never excluded (ADR-0174 decision 6): 2402, 2404 and 2502 recorded
nothing (BL-1322) and 2407 had curl exit 6 (BL-1323). All four pass on `linux-x64` now: 2402, 2404
and 2502 from commit `0cd51f95` (BL-1325) and 2407 from commit `4ac7b2c7` (BL-1326). `win-x64` and
`osx-arm64` still skip them.

BL-1149 (2026-11-14) moved Linux and macOS to commit `145f16b2`, from [CI run 43651751537](https://github.com/StewartScottRogers/Surl/actions/runs/43651751537) (PR #36): 956, 957 and 958 now pass on both (`RCPT` and `VRFY` answer `501` for a non-ASCII address unless the case lists `SMTPUTF8`, as upstream `ftpserver.pl` does), so each is 1,316 passed, 0 failed and both failures files are empty. The paragraph below is the earlier BL-1142 record, kept as history.

BL-1142 (2026-11-14) recorded all three rows at commit `c3011bee`, which contains BL-1126 to BL-1134, BL-1136,
BL-1137, BL-1139, BL-1140, BL-1141 and BL-1143 to BL-1147. Linux and macOS come from CI run
[43650373643](https://github.com/StewartScottRogers/Surl/actions/runs/43650373643) (`workflow_dispatch` on
`factory/phase-1`): 1,316 runnable, 1,313 passed, 3 failed, 697 skipped on each, and the two results files are
identical, so 4001 now passes on macOS too. The Windows row is a local run of the same commit (1,185 runnable, all
passed, 828 skipped; 1452 passes). Still failing on Linux and macOS: 956 (`protocol`, curl sent `DATA` where the case
expects `QUIT`), 957 and 958 (`errorcode`, curl exits 0, the case expects 8); BL-1127 named them and a follow-up task
holds them. Every other case named by the tasks above passes, and no `servercmd-unsupported` or
`server-half-not-composed` skip is left on any platform. The same CI run's macOS fast-test leg failed
`UpgradeToTlsAsync_TransportResetDuringHandshake_ThrowsTlsHandshakeException` (an `IOException` where
`TlsHandshakeException` was expected), which is not part of this measurement.

BL-1121 (2026-11-14) recorded the Linux and macOS rows from CI run
[43629075978](https://github.com/StewartScottRogers/Surl/actions/runs/43629075978) (`workflow_dispatch` on
`factory/phase-1`, head `356da7cd`, which contains BL-1117 to BL-1120): the first with the http/2, http/3 and
mail-TLS server halves composed. Linux is 1,281 runnable, 1,259 passed, 22 failed, 732 skipped; macOS is 1,281
runnable, 1,258 passed, 23 failed, 732 skipped (4001 fails `errorcode` on macOS only, as before). Cases 1700, 1701,
1702, 2403, 2500, 2503, 987, 988 and 989 all pass on both legs. No `server-not-built` skip is left; the two
`server-half-not-composed` skips are `https-mtls`. The failures are 165, 955-958, 962-968 and 1800 (`protocol`),
311, 312, 1072 and 1073 (`errorcode`), 469 (`stderr`), 1448, 2046 and 2047 (`stdout`) and 1452 (`timeout`).

BL-1120 (2026-11-14) composed the `imaps`, `pop3s` and `smtps` server halves: the IMAP, POP3 and SMTP case servers
also listen behind implicit TLS on `127.0.0.1`, and `%IMAPSPORT`, `%POP3SPORT` and `%SMTPSPORT` are their ports. Cases
987, 988 and 989 no longer skip `server-half-not-composed` and pass on the Windows reference build (1,155 runnable,
1,154 passed, 1 failed, 858 skipped); no case that passed fails. Linux and macOS rows come from BL-1121's CI run, below.

BL-1072 (2026-11-12) composed the `http-ipv6` server half: the plaintext HTTP half also binds `[::1]` and
`%HTTP6PORT` is its port. The 10 cases that named it (1230 among them) no longer skip
`server-half-not-composed:http-ipv6`; the Windows run is 1,152 runnable, 1,144 passed, 8 failed, 861 skipped, and 14
cases newly pass (30, 37, 240, 242, 263, 1046, 1230, 1265, 1324, 1408, 1456, 2002, 2003, 3202). Linux and macOS keep
their numbers until their next CI run.

BL-856 (2026-11-12) added the 6 cases that fail only on a byte upstream's test server chose: MQTT
1190, 1192, 2204, 3018 and 1640 (RETAIN set on a new subscription's `PUBLISH`) and TFTP 283 (ERROR 1
for a missing file). None is on a passing list, so on every platform they move from **Failed** and
**Runnable** to **Skipped** and **test-server-choice** without a new run (the Windows numbers are
BL-776's run less these 6; Linux and macOS are BL-776's arithmetic less these 6).

BL-1071 (2026-11-12) found why 1297 timed out: its origin is the HTTP half, whose `<data>` part is empty, and
BL-1078 had made that half hold the connection open on an empty part (for 1548's raw HTTP/1.0 telnet probe);
upstream's `sws` closes after a zero-byte reply, so curl, waiting through the tunnel, never saw the close. The HTTP
half now closes after an empty part on an HTTP/1.1 request and holds it open on HTTP/1.0 (ADR-0152). A local run of
1297 and 1548 passes both; 1297 is on the Windows list (1,130 passed, 12 failed); the other rows keep their numbers
until their next CI run.

BL-776 (2026-11-12) added the 24 FTP cases that verify upstream's greeting banner (1349-1354,
1357-1362, 1379-1384, 1387-1392) to the exclusions file. The Windows row is a local run: 1,148
runnable, 1,129 passed, 19 failed, 865 skipped, 28 `test-server-choice`. Linux and macOS lose the
same 24 from **Failed**, **Runnable** and add them to **Skipped** without a new run (they failed
`file2` there too). Test 1847 failed `protocol` in one of three local runs and passed in the
other two, so it is intermittent.

BL-689 (2026-11-12) made the selection rules read the exclusions file's 4 rows (802, 818, 861,
897). On every reference pin each of them reaches decision 5's check
(`UpstreamTestCaseCorpusTests`) and none is on a passing list, so each was one of the runs'
failures below; the rows move them from **Failed** and **Runnable** to **Skipped** and
**test-server-choice** without a new run. The failure counts quoted below are the runs' own,
those 4 included.

Linux and macOS: CI run
[42203619501](https://github.com/StewartScottRogers/Surl/actions/runs/42203619501) (`master`,
commit `8eb0301b`), whose `upstream-test-case-results-<platform>` artifacts hold each leg's
results file and passing list now that BL-393 fixed their upload path. The two legs agree on every case but 4001, which passes on Linux
and fails `errorcode` on macOS. Both skip fewer cases than Windows, chiefly `feature-missing`
(127 on Windows, 12 here: their reference builds have features the Windows one lacks). Of the
83 Linux failures 31 differ in `protocol`, 24 in `file2` (upstream's test-server banner, BL-776),
8 in `data`, 7 in `errorcode`, 4 each in `stdout` and `timeout`, 3 in `stderr` and 1 each in
`file` and `upload`.

Windows: the run of BL-562's changes, the first with the `socks4`, `socks5` and `socks5unix` server halves
composed (`SocksUpstreamTestCaseServer` on `%SOCKSPORT`, a SOCKS4 and a SOCKS5 listener, and on `%SOCKSUNIXPATH`;
every request goes to `127.0.0.1`, or to the case's `backendport`, as upstream's `socksd` does). All 22 cases that
run on Windows pass: 700, 701, 702, 703, 706, 707, 708, 709, 710, 711, 712, 713, 715, 716, 717, 719, 720, 721, 728, 729,
742 and 2055 (715 and 2055 now that BL-556 built `http-proxy`). 1467, 1468 and 1470 skip `feature-missing:!win32`
and run on the Linux and macOS pins at their next CI run. The same run found 1548 failing `errorcode` (curl exits 0,
the case expects 28): BL-683 made the HTTP half close a connection whose reply part is empty, which 1548 relied on
being held open - not a SOCKS change; its number stays in the list.

The run before, of BL-556's changes, the first with the `http-proxy` and `https-proxy` server halves
composed (`HttpProxyUpstreamTestCaseServer` on `%PROXYPORT`, and on `%HTTPSPROXYPORT` behind TLS; every
tunnel goes to `127.0.0.1` at the `CONNECT`'s port, as upstream's `sws` sends it). Of the 29 cases that
named them, 25 pass (80, 83, 95, 275, 445, 714, 744, 1078, 1287, 1288, 1319, 1320, 1321, 1428, 1586, 1630,
1631, 1632, 1849, 1904, 2050, 2107, 3028, 3106, 3401), 1297 fails `timeout`, 1230 skips
`server-half-not-composed:http-ipv6`, and 715 and 2055 keep `server-not-built:socks5`. No case that passed
fails. Linux and macOS keep their rows above until their next CI run.

The run before, of BL-898's changes: a case naming several servers is no longer skipped for a
`<servercmd>` word that one of them implements (cases 779 and 795, `http` then `imap`, `AUTH`), and each
server half gets the lines its own row implements. Both pass; none that passed fails.

The run before, of BL-549's changes on top of commit `153bbc14`, the first with the `http-unix`
server half composed: the plaintext HTTP server half also listens on a Unix domain socket file in
a short folder of its own under the temporary folder, named to curl as `%HTTPUNIXPATH`. Both
`http-unix` cases, 1435 and 1436, pass, and none that passed fails; `server-not-built` falls by
those 2. Linux and macOS keep `server-not-built:http-unix` in their row above until their next CI
run, which covers both cases on their reference pins (each reports `UnixSockets`).

The run before, of BL-681's changes on top of commit `5ac86cca`, was the one where the HTTP server half reads
past a PROXY protocol version 1 header before the first request and records it as the first
received line. 3 more cases pass - 1455, 3201 and 3220 - and none that passed fails. The skips are
unchanged.

The run before, of BL-680's changes on top of commit `f20ac200`, was the one where the HTTP server half takes
the reply part from the digits right after the request target's last `/`, query included
(`/data/10240002.txt` names part 2). 19 more cases pass - 11, 28, 40, 43, 187, 276, 309, 1024,
1025, 1031, 1051, 1052, 1053, 1064, 1065, 1067, 1138, 1168 and 2081 - and none that passed
fails. The skips are unchanged.

The run before, of BL-879's changes on top of commit `53a7920c`, was the first with the `imap`,
`pop3` and `smtp` server halves composed (plaintext, on `127.0.0.1` and `[::1]`). The mail family -
every case naming `imap`, `pop3` or `smtp`, 216 at the tag - ran 160: 146 pass, 14 fail (BL-879's
Notes group them; BL-896 to BL-899 and the exclusions file take them), and 56 skip. `imaps`,
`pop3s` and `smtps` (one case each) still skip `server-half-not-composed`. Every other family is as
BL-397 left it.

The run before that, of BL-397's changes on top of commit `f83e4c79`, was the first with the `scp`, `sftp`
and `smb` server halves composed: Surl's own SSH and SMB servers serving the case's files. The
`smb` cases run with the supplementary build ADR-0030 pinned for SMB, since the reference build has
no `smb`. Of the new servers: SFTP 24 ran, 24 pass; SCP 14 ran, 14 pass; SMB 2 ran, 2 pass; and
2004, which uses TFTP, SFTP and SCP in turn, passes. The other 20 cases naming `scp` or `sftp` skip:
14 run a Perl `<precheck>` (9) or `<postcheck>` (5), 2 are libtests, 2 unit tests, 1 needs an HTTP
proxy (445), and 632 names a port nothing listens on, so it needs no server half. Every other family is as
BL-396 left it: HTTP 686 ran (651 pass), FTP 202 ran (178 pass; the 24 that fail each verify
upstream's test-server greeting banner in a `-D` file, BL-776), TFTP 15 ran, 13 pass (2002 and
2003, which use HTTP, FTP and TFTP in turn, fail); MQTT 11 ran, 6 pass; Gopher 5 ran, 5 pass; DICT
1 ran, 1 pass; TELNET 1 ran, 0 pass. BL-396's Notes group those failures and name their tasks.

### Skipped, by reason

| Reason | `win-x64` | `linux-x64` | `osx-arm64` | `osx-x64` | `linux-arm64` | `win-arm64` |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| `debug-build` | 50 | 0 | 50 | 50 | 50 | 50 |
| `disabled-upstream` | 19 | 14 | 14 | 14 | 14 | 14 |
| `feature-missing:<name>` | 116 | 71 | 16 | 16 | 16 | 127 |
| `libtest` | 352 | 0 | 353 | 353 | 353 | 353 |
| `no-server-half` | 91 | 127 | 91 | 91 | 91 | 91 |
| `perl-command` | 27 | 27 | 27 | 27 | 27 | 27 |
| `postcheck` | 6 | 6 | 6 | 6 | 6 | 6 |
| `precheck` | 3 | 1 | 3 | 3 | 1 | 3 |
| `protocol-missing:<name>` | 0 | 0 | 0 | 0 | 0 | 0 |
| `server-half-not-composed:<name>` | 0 | 0 | 0 | 0 | 0 | 0 |
| `server-not-built:<name>` | 0 | 0 | 0 | 0 | 0 | 0 |
| `servercmd-unsupported:<command>` | 0 | 0 | 0 | 0 | 0 | 0 |
| `strippart-unsupported` | 0 | 0 | 0 | 0 | 0 | 0 |
| `test-server-choice` | 34 | 34 | 34 | 34 | 34 | 34 |
| `unittest` | 82 | 82 | 82 | 82 | 82 | 82 |
| `unparsable` | 0 | 0 | 0 | 0 | 0 | 0 |


## Releases

Before Stewart tags `v<version>`, the release commit adds one row per platform here, copied from
the current table; `.github/workflows/release.yml` puts the rows for the tag's version at the top
of the release notes and fails when there are none. `0.1.0` is the first release (Stewart,
2026-11-16).

| Version | Platform | Commit | Reference pin SHA-256 | Runnable | Passed | Failed | Skipped | test-server-choice | Pass rate |
| --- | --- | --- | --- | ---: | ---: | ---: | ---: | ---: | ---: |
| `0.1.0` | `win-x64` | `c3011bee` | `0E773709C3A44DB47B88B71351D902027682ED87C3BD3821009E454BACCA8778` | 1,185 | 1,185 | 0 | 828 | 34 | 100.0% |
| `0.1.0` | `linux-x64` | `145f16b2` | `153CA463957609117D21A848BE29B70691B85F9E5CC9370C7DAA037B839A4E45` | 1,316 | 1,316 | 0 | 697 | 34 | 100.0% |
| `0.1.0` | `osx-arm64` | `145f16b2` | `04E0E69BCD3BD814EC093551A0447AC14EDEEA9D395B468A2025DCB3F766EEBF` | 1,316 | 1,316 | 0 | 697 | 34 | 100.0% |
| `0.1.1` | `win-x64` | `c3011bee` | `0E773709C3A44DB47B88B71351D902027682ED87C3BD3821009E454BACCA8778` | 1,185 | 1,185 | 0 | 828 | 34 | 100.0% |
| `0.1.1` | `linux-x64` | `4ac7b2c7` | `153CA463957609117D21A848BE29B70691B85F9E5CC9370C7DAA037B839A4E45` | 1,326 | 1,326 | 0 | 687 | 34 | 100.0% |
| `0.1.1` | `osx-arm64` | `145f16b2` | `04E0E69BCD3BD814EC093551A0447AC14EDEEA9D395B468A2025DCB3F766EEBF` | 1,316 | 1,316 | 0 | 697 | 34 | 100.0% |
| `0.1.2` | `win-x64` | `c3011bee` | `0E773709C3A44DB47B88B71351D902027682ED87C3BD3821009E454BACCA8778` | 1,185 | 1,185 | 0 | 828 | 34 | 100.0% |
| `0.1.2` | `linux-x64` | `4ac7b2c7` | `153CA463957609117D21A848BE29B70691B85F9E5CC9370C7DAA037B839A4E45` | 1,326 | 1,326 | 0 | 687 | 34 | 100.0% |
| `0.1.2` | `osx-arm64` | `145f16b2` | `04E0E69BCD3BD814EC093551A0447AC14EDEEA9D395B468A2025DCB3F766EEBF` | 1,316 | 1,316 | 0 | 697 | 34 | 100.0% |
| `0.1.3` | `win-x64` | `c3011bee` | `0E773709C3A44DB47B88B71351D902027682ED87C3BD3821009E454BACCA8778` | 1,185 | 1,185 | 0 | 828 | 34 | 100.0% |
| `0.1.3` | `linux-x64` | `4ac7b2c7` | `153CA463957609117D21A848BE29B70691B85F9E5CC9370C7DAA037B839A4E45` | 1,326 | 1,326 | 0 | 687 | 34 | 100.0% |
| `0.1.3` | `osx-arm64` | `145f16b2` | `04E0E69BCD3BD814EC093551A0447AC14EDEEA9D395B468A2025DCB3F766EEBF` | 1,316 | 1,316 | 0 | 697 | 34 | 100.0% |
| `0.1.4` | `win-x64` | `c3011bee` | `0E773709C3A44DB47B88B71351D902027682ED87C3BD3821009E454BACCA8778` | 1,185 | 1,185 | 0 | 828 | 34 | 100.0% |
| `0.1.4` | `linux-x64` | `4ac7b2c7` | `153CA463957609117D21A848BE29B70691B85F9E5CC9370C7DAA037B839A4E45` | 1,326 | 1,326 | 0 | 687 | 34 | 100.0% |
| `0.1.4` | `osx-arm64` | `145f16b2` | `04E0E69BCD3BD814EC093551A0447AC14EDEEA9D395B468A2025DCB3F766EEBF` | 1,316 | 1,316 | 0 | 697 | 34 | 100.0% |
| `0.1.5` | `win-x64` | `c3011bee` | `0E773709C3A44DB47B88B71351D902027682ED87C3BD3821009E454BACCA8778` | 1,185 | 1,185 | 0 | 828 | 34 | 100.0% |
| `0.1.5` | `linux-x64` | `4ac7b2c7` | `153CA463957609117D21A848BE29B70691B85F9E5CC9370C7DAA037B839A4E45` | 1,326 | 1,326 | 0 | 687 | 34 | 100.0% |
| `0.1.5` | `osx-arm64` | `145f16b2` | `04E0E69BCD3BD814EC093551A0447AC14EDEEA9D395B468A2025DCB3F766EEBF` | 1,316 | 1,316 | 0 | 697 | 34 | 100.0% |
| `0.1.6` | `win-x64` | `c3011bee` | `0E773709C3A44DB47B88B71351D902027682ED87C3BD3821009E454BACCA8778` | 1,185 | 1,185 | 0 | 828 | 34 | 100.0% |
| `0.1.6` | `linux-x64` | `4ac7b2c7` | `153CA463957609117D21A848BE29B70691B85F9E5CC9370C7DAA037B839A4E45` | 1,326 | 1,326 | 0 | 687 | 34 | 100.0% |
| `0.1.6` | `osx-arm64` | `145f16b2` | `04E0E69BCD3BD814EC093551A0447AC14EDEEA9D395B468A2025DCB3F766EEBF` | 1,316 | 1,316 | 0 | 697 | 34 | 100.0% |
| `0.1.7` | `win-x64` | `c3011bee` | `0E773709C3A44DB47B88B71351D902027682ED87C3BD3821009E454BACCA8778` | 1,185 | 1,185 | 0 | 828 | 34 | 100.0% |
| `0.1.7` | `linux-x64` | `4ac7b2c7` | `153CA463957609117D21A848BE29B70691B85F9E5CC9370C7DAA037B839A4E45` | 1,326 | 1,326 | 0 | 687 | 34 | 100.0% |
| `0.1.7` | `osx-arm64` | `145f16b2` | `04E0E69BCD3BD814EC093551A0447AC14EDEEA9D395B468A2025DCB3F766EEBF` | 1,316 | 1,316 | 0 | 697 | 34 | 100.0% |
| `0.1.8` | `win-x64` | `c3011bee` | `0E773709C3A44DB47B88B71351D902027682ED87C3BD3821009E454BACCA8778` | 1,185 | 1,185 | 0 | 828 | 34 | 100.0% |
| `0.1.8` | `linux-x64` | `4ac7b2c7` | `153CA463957609117D21A848BE29B70691B85F9E5CC9370C7DAA037B839A4E45` | 1,326 | 1,326 | 0 | 687 | 34 | 100.0% |
| `0.1.8` | `osx-arm64` | `145f16b2` | `04E0E69BCD3BD814EC093551A0447AC14EDEEA9D395B468A2025DCB3F766EEBF` | 1,316 | 1,316 | 0 | 697 | 34 | 100.0% |
| `0.1.9` | `win-x64` | `c3011bee` | `0E773709C3A44DB47B88B71351D902027682ED87C3BD3821009E454BACCA8778` | 1,185 | 1,185 | 0 | 828 | 34 | 100.0% |
| `0.1.9` | `linux-x64` | `4ac7b2c7` | `153CA463957609117D21A848BE29B70691B85F9E5CC9370C7DAA037B839A4E45` | 1,326 | 1,326 | 0 | 687 | 34 | 100.0% |
| `0.1.9` | `osx-arm64` | `145f16b2` | `04E0E69BCD3BD814EC093551A0447AC14EDEEA9D395B468A2025DCB3F766EEBF` | 1,316 | 1,316 | 0 | 697 | 34 | 100.0% |
| `0.1.10` | `win-x64` | `c3011bee` | `0E773709C3A44DB47B88B71351D902027682ED87C3BD3821009E454BACCA8778` | 1,185 | 1,185 | 0 | 828 | 34 | 100.0% |
| `0.1.10` | `linux-x64` | `4ac7b2c7` | `153CA463957609117D21A848BE29B70691B85F9E5CC9370C7DAA037B839A4E45` | 1,326 | 1,326 | 0 | 687 | 34 | 100.0% |
| `0.1.10` | `osx-arm64` | `145f16b2` | `04E0E69BCD3BD814EC093551A0447AC14EDEEA9D395B468A2025DCB3F766EEBF` | 1,316 | 1,316 | 0 | 697 | 34 | 100.0% |
| `0.1.11` | `win-x64` | `c3011bee` | `0E773709C3A44DB47B88B71351D902027682ED87C3BD3821009E454BACCA8778` | 1,185 | 1,185 | 0 | 828 | 34 | 100.0% |
| `0.1.11` | `linux-x64` | `4ac7b2c7` | `153CA463957609117D21A848BE29B70691B85F9E5CC9370C7DAA037B839A4E45` | 1,326 | 1,326 | 0 | 687 | 34 | 100.0% |
| `0.1.11` | `osx-arm64` | `145f16b2` | `04E0E69BCD3BD814EC093551A0447AC14EDEEA9D395B468A2025DCB3F766EEBF` | 1,316 | 1,316 | 0 | 697 | 34 | 100.0% |
| `0.1.12` | `win-x64` | `c3011bee` | `0E773709C3A44DB47B88B71351D902027682ED87C3BD3821009E454BACCA8778` | 1,185 | 1,185 | 0 | 828 | 34 | 100.0% |
| `0.1.12` | `linux-x64` | `4ac7b2c7` | `153CA463957609117D21A848BE29B70691B85F9E5CC9370C7DAA037B839A4E45` | 1,326 | 1,326 | 0 | 687 | 34 | 100.0% |
| `0.1.12` | `osx-arm64` | `145f16b2` | `04E0E69BCD3BD814EC093551A0447AC14EDEEA9D395B468A2025DCB3F766EEBF` | 1,316 | 1,316 | 0 | 697 | 34 | 100.0% |
| `0.1.13` | `win-x64` | `c3011bee` | `0E773709C3A44DB47B88B71351D902027682ED87C3BD3821009E454BACCA8778` | 1,185 | 1,185 | 0 | 828 | 34 | 100.0% |
| `0.1.13` | `linux-x64` | `4ac7b2c7` | `153CA463957609117D21A848BE29B70691B85F9E5CC9370C7DAA037B839A4E45` | 1,326 | 1,326 | 0 | 687 | 34 | 100.0% |
| `0.1.13` | `osx-arm64` | `145f16b2` | `04E0E69BCD3BD814EC093551A0447AC14EDEEA9D395B468A2025DCB3F766EEBF` | 1,316 | 1,316 | 0 | 697 | 34 | 100.0% |
| `0.1.14` | `win-x64` | `c3011bee` | `0E773709C3A44DB47B88B71351D902027682ED87C3BD3821009E454BACCA8778` | 1,185 | 1,185 | 0 | 828 | 34 | 100.0% |
| `0.1.14` | `linux-x64` | `4ac7b2c7` | `153CA463957609117D21A848BE29B70691B85F9E5CC9370C7DAA037B839A4E45` | 1,326 | 1,326 | 0 | 687 | 34 | 100.0% |
| `0.1.14` | `osx-arm64` | `145f16b2` | `04E0E69BCD3BD814EC093551A0447AC14EDEEA9D395B468A2025DCB3F766EEBF` | 1,316 | 1,316 | 0 | 697 | 34 | 100.0% |
| `0.1.15` | `win-x64` | `c3011bee` | `0E773709C3A44DB47B88B71351D902027682ED87C3BD3821009E454BACCA8778` | 1,185 | 1,185 | 0 | 828 | 34 | 100.0% |
| `0.1.15` | `linux-x64` | `4ac7b2c7` | `153CA463957609117D21A848BE29B70691B85F9E5CC9370C7DAA037B839A4E45` | 1,326 | 1,326 | 0 | 687 | 34 | 100.0% |
| `0.1.15` | `osx-arm64` | `145f16b2` | `04E0E69BCD3BD814EC093551A0447AC14EDEEA9D395B468A2025DCB3F766EEBF` | 1,316 | 1,316 | 0 | 697 | 34 | 100.0% |
| `0.1.16` | `win-x64` | `c3011bee` | `0E773709C3A44DB47B88B71351D902027682ED87C3BD3821009E454BACCA8778` | 1,185 | 1,185 | 0 | 828 | 34 | 100.0% |
| `0.1.16` | `linux-x64` | `4ac7b2c7` | `153CA463957609117D21A848BE29B70691B85F9E5CC9370C7DAA037B839A4E45` | 1,326 | 1,326 | 0 | 687 | 34 | 100.0% |
| `0.1.16` | `osx-arm64` | `145f16b2` | `04E0E69BCD3BD814EC093551A0447AC14EDEEA9D395B468A2025DCB3F766EEBF` | 1,316 | 1,316 | 0 | 697 | 34 | 100.0% |
| `0.1.17` | `win-x64` | `1ffe549f` | `0E773709C3A44DB47B88B71351D902027682ED87C3BD3821009E454BACCA8778` | 1,205 | 1,205 | 0 | 808 | 34 | 100.0% |
| `0.1.17` | `linux-x64` | `48cba9ef` | `153CA463957609117D21A848BE29B70691B85F9E5CC9370C7DAA037B839A4E45` | 1,505 | 1,505 | 0 | 508 | 34 | 100.0% |
| `0.1.17` | `osx-arm64` | `ef451595` | `04E0E69BCD3BD814EC093551A0447AC14EDEEA9D395B468A2025DCB3F766EEBF` | 1,336 | 1,336 | 0 | 677 | 34 | 100.0% |
| `0.1.18` | `win-x64` | `1ffe549f` | `0E773709C3A44DB47B88B71351D902027682ED87C3BD3821009E454BACCA8778` | 1,205 | 1,205 | 0 | 808 | 34 | 100.0% |
| `0.1.18` | `linux-x64` | `48cba9ef` | `153CA463957609117D21A848BE29B70691B85F9E5CC9370C7DAA037B839A4E45` | 1,505 | 1,505 | 0 | 508 | 34 | 100.0% |
| `0.1.18` | `osx-arm64` | `ef451595` | `04E0E69BCD3BD814EC093551A0447AC14EDEEA9D395B468A2025DCB3F766EEBF` | 1,336 | 1,336 | 0 | 677 | 34 | 100.0% |
| `0.4.0-preview.24` | `win-x64` | `1ffe549f` | `0E773709C3A44DB47B88B71351D902027682ED87C3BD3821009E454BACCA8778` | 1,205 | 1,205 | 0 | 808 | 34 | 100.0% |
| `0.4.0-preview.24` | `linux-x64` | `48cba9ef` | `153CA463957609117D21A848BE29B70691B85F9E5CC9370C7DAA037B839A4E45` | 1,505 | 1,505 | 0 | 508 | 34 | 100.0% |
| `0.4.0-preview.24` | `osx-arm64` | `ef451595` | `04E0E69BCD3BD814EC093551A0447AC14EDEEA9D395B468A2025DCB3F766EEBF` | 1,336 | 1,336 | 0 | 677 | 34 | 100.0% |
| `0.4.0-preview.25` | `win-x64` | `1ffe549f` | `0E773709C3A44DB47B88B71351D902027682ED87C3BD3821009E454BACCA8778` | 1,205 | 1,205 | 0 | 808 | 34 | 100.0% |
| `0.4.0-preview.25` | `linux-x64` | `48cba9ef` | `153CA463957609117D21A848BE29B70691B85F9E5CC9370C7DAA037B839A4E45` | 1,505 | 1,505 | 0 | 508 | 34 | 100.0% |
| `0.4.0-preview.25` | `osx-arm64` | `ef451595` | `04E0E69BCD3BD814EC093551A0447AC14EDEEA9D395B468A2025DCB3F766EEBF` | 1,336 | 1,336 | 0 | 677 | 34 | 100.0% |
| `0.4.0-preview.28` | `win-x64` | `1ffe549f` | `0E773709C3A44DB47B88B71351D902027682ED87C3BD3821009E454BACCA8778` | 1,205 | 1,205 | 0 | 808 | 34 | 100.0% |
| `0.4.0-preview.28` | `linux-x64` | `48cba9ef` | `153CA463957609117D21A848BE29B70691B85F9E5CC9370C7DAA037B839A4E45` | 1,505 | 1,505 | 0 | 508 | 34 | 100.0% |
| `0.4.0-preview.28` | `osx-arm64` | `ef451595` | `04E0E69BCD3BD814EC093551A0447AC14EDEEA9D395B468A2025DCB3F766EEBF` | 1,336 | 1,336 | 0 | 677 | 34 | 100.0% |
| `0.4.0-preview.29` | `win-x64` | `1ffe549f` | `0E773709C3A44DB47B88B71351D902027682ED87C3BD3821009E454BACCA8778` | 1,205 | 1,205 | 0 | 808 | 34 | 100.0% |
| `0.4.0-preview.29` | `linux-x64` | `48cba9ef` | `153CA463957609117D21A848BE29B70691B85F9E5CC9370C7DAA037B839A4E45` | 1,505 | 1,505 | 0 | 508 | 34 | 100.0% |
| `0.4.0-preview.30` | `win-x64` | `1ffe549f` | `0E773709C3A44DB47B88B71351D902027682ED87C3BD3821009E454BACCA8778` | 1,205 | 1,205 | 0 | 808 | 34 | 100.0% |
| `0.4.0-preview.30` | `linux-x64` | `48cba9ef` | `153CA463957609117D21A848BE29B70691B85F9E5CC9370C7DAA037B839A4E45` | 1,505 | 1,505 | 0 | 508 | 34 | 100.0% |
| `0.4.0-preview.30` | `osx-arm64` | `ef451595` | `04E0E69BCD3BD814EC093551A0447AC14EDEEA9D395B468A2025DCB3F766EEBF` | 1,336 | 1,336 | 0 | 677 | 34 | 100.0% |
| `0.4.0-preview.31` | `win-x64` | `1ffe549f` | `0E773709C3A44DB47B88B71351D902027682ED87C3BD3821009E454BACCA8778` | 1,205 | 1,205 | 0 | 808 | 34 | 100.0% |
| `0.4.0-preview.31` | `linux-x64` | `48cba9ef` | `153CA463957609117D21A848BE29B70691B85F9E5CC9370C7DAA037B839A4E45` | 1,505 | 1,505 | 0 | 508 | 34 | 100.0% |
| `0.4.0-preview.31` | `osx-arm64` | `ef451595` | `04E0E69BCD3BD814EC093551A0447AC14EDEEA9D395B468A2025DCB3F766EEBF` | 1,336 | 1,336 | 0 | 677 | 34 | 100.0% |
| `0.4.0-preview.32` | `win-x64` | `1ffe549f` | `0E773709C3A44DB47B88B71351D902027682ED87C3BD3821009E454BACCA8778` | 1,205 | 1,205 | 0 | 808 | 34 | 100.0% |
| `0.4.0-preview.32` | `linux-x64` | `48cba9ef` | `153CA463957609117D21A848BE29B70691B85F9E5CC9370C7DAA037B839A4E45` | 1,505 | 1,505 | 0 | 508 | 34 | 100.0% |
| `0.4.0-preview.33` | `win-x64` | `1ffe549f` | `0E773709C3A44DB47B88B71351D902027682ED87C3BD3821009E454BACCA8778` | 1,205 | 1,205 | 0 | 808 | 34 | 100.0% |
| `0.4.0-preview.33` | `linux-x64` | `48cba9ef` | `153CA463957609117D21A848BE29B70691B85F9E5CC9370C7DAA037B839A4E45` | 1,505 | 1,505 | 0 | 508 | 34 | 100.0% |
| `0.4.0-preview.35` | `win-x64` | `1ffe549f` | `0E773709C3A44DB47B88B71351D902027682ED87C3BD3821009E454BACCA8778` | 1,205 | 1,205 | 0 | 808 | 34 | 100.0% |
| `0.4.0-preview.35` | `linux-x64` | `48cba9ef` | `153CA463957609117D21A848BE29B70691B85F9E5CC9370C7DAA037B839A4E45` | 1,505 | 1,505 | 0 | 508 | 34 | 100.0% |
| `0.4.0-preview.36` | `win-x64` | `1ffe549f` | `0E773709C3A44DB47B88B71351D902027682ED87C3BD3821009E454BACCA8778` | 1,205 | 1,205 | 0 | 808 | 34 | 100.0% |
| `0.4.0-preview.36` | `linux-x64` | `48cba9ef` | `153CA463957609117D21A848BE29B70691B85F9E5CC9370C7DAA037B839A4E45` | 1,505 | 1,505 | 0 | 508 | 34 | 100.0% |
| `0.4.0-preview.36` | `osx-x64` | `af88bd80` | `D7FF98407835D4D54B6F6AA2164B63956073342E14A354C48166F01D169F4EBA` | 1,336 | 1,336 | 0 | 677 | 34 | 100.0% |
| `0.4.0-preview.37` | `win-x64` | `1ffe549f` | `0E773709C3A44DB47B88B71351D902027682ED87C3BD3821009E454BACCA8778` | 1,205 | 1,205 | 0 | 808 | 34 | 100.0% |
| `0.4.0-preview.37` | `linux-x64` | `48cba9ef` | `153CA463957609117D21A848BE29B70691B85F9E5CC9370C7DAA037B839A4E45` | 1,505 | 1,505 | 0 | 508 | 34 | 100.0% |
| `0.4.0-preview.37` | `osx-x64` | `af88bd80` | `D7FF98407835D4D54B6F6AA2164B63956073342E14A354C48166F01D169F4EBA` | 1,336 | 1,336 | 0 | 677 | 34 | 100.0% |
| `0.4.0-preview.37` | `linux-arm64` | `e8c3fc95` | `1CD1DF1734854A9A427EA012E36306980F256C1A03AFED1F1F552D790FF474AE` | 1,338 | 1,338 | 0 | 675 | 34 | 100.0% |
| `0.4.0-preview.37` | `win-arm64` | `e8c3fc95` | `AC672E4AF690B313C58CFB63537783604A7F28BF681CEA55B21F880D55D9736E` | 1,225 | 1,225 | 0 | 788 | 34 | 100.0% |
| `0.4.0-preview.38` | `win-x64` | `1ffe549f` | `0E773709C3A44DB47B88B71351D902027682ED87C3BD3821009E454BACCA8778` | 1,205 | 1,205 | 0 | 808 | 34 | 100.0% |
| `0.4.0-preview.38` | `linux-x64` | `48cba9ef` | `153CA463957609117D21A848BE29B70691B85F9E5CC9370C7DAA037B839A4E45` | 1,505 | 1,505 | 0 | 508 | 34 | 100.0% |
| `0.4.0-preview.38` | `osx-x64` | `af88bd80` | `D7FF98407835D4D54B6F6AA2164B63956073342E14A354C48166F01D169F4EBA` | 1,336 | 1,336 | 0 | 677 | 34 | 100.0% |
| `0.4.0-preview.38` | `linux-arm64` | `e8c3fc95` | `1CD1DF1734854A9A427EA012E36306980F256C1A03AFED1F1F552D790FF474AE` | 1,338 | 1,338 | 0 | 675 | 34 | 100.0% |
| `0.4.0-preview.38` | `win-arm64` | `e8c3fc95` | `AC672E4AF690B313C58CFB63537783604A7F28BF681CEA55B21F880D55D9736E` | 1,225 | 1,225 | 0 | 788 | 34 | 100.0% |
| `1.0.0` | `win-x64` | `1ffe549f` | `0E773709C3A44DB47B88B71351D902027682ED87C3BD3821009E454BACCA8778` | 1,205 | 1,205 | 0 | 808 | 34 | 100.0% |
| `1.0.0` | `linux-x64` | `48cba9ef` | `153CA463957609117D21A848BE29B70691B85F9E5CC9370C7DAA037B839A4E45` | 1,505 | 1,505 | 0 | 508 | 34 | 100.0% |
| `1.0.0` | `osx-x64` | `af88bd80` | `D7FF98407835D4D54B6F6AA2164B63956073342E14A354C48166F01D169F4EBA` | 1,336 | 1,336 | 0 | 677 | 34 | 100.0% |
| `1.0.0` | `linux-arm64` | `e8c3fc95` | `1CD1DF1734854A9A427EA012E36306980F256C1A03AFED1F1F552D790FF474AE` | 1,338 | 1,338 | 0 | 675 | 34 | 100.0% |
| `1.0.0` | `win-arm64` | `e8c3fc95` | `AC672E4AF690B313C58CFB63537783604A7F28BF681CEA55B21F880D55D9736E` | 1,225 | 1,225 | 0 | 788 | 34 | 100.0% |
| `1.0.1` | `win-x64` | `071783f5` | `0E773709C3A44DB47B88B71351D902027682ED87C3BD3821009E454BACCA8778` | 1,233 | 1,233 | 0 | 780 | 34 | 100.0% |
| `1.0.1` | `linux-x64` | `d6a9b993` | `153CA463957609117D21A848BE29B70691B85F9E5CC9370C7DAA037B839A4E45` | 1,651 | 1,651 | 0 | 362 | 34 | 100.0% |
| `1.0.1` | `osx-x64` | `48f645f6` | `D7FF98407835D4D54B6F6AA2164B63956073342E14A354C48166F01D169F4EBA` | 1,337 | 1,337 | 0 | 676 | 34 | 100.0% |
| `1.0.1` | `linux-arm64` | `48f645f6` | `1CD1DF1734854A9A427EA012E36306980F256C1A03AFED1F1F552D790FF474AE` | 1,339 | 1,339 | 0 | 674 | 34 | 100.0% |
| `1.0.1` | `win-arm64` | `48f645f6` | `AC672E4AF690B313C58CFB63537783604A7F28BF681CEA55B21F880D55D9736E` | 1,226 | 1,226 | 0 | 787 | 34 | 100.0% |

### Why 1072, 1073 and 4001 fail on CI (2026-11-14)

[CI run 43637240745](https://github.com/StewartScottRogers/Surl/actions/runs/43637240745) (head `ca55e264`) shows
why three cases fail off Windows. Cases 1072 and 1073 (`linux-x64`, `osx-arm64`): curl exits 65
(`seek callback returned error 2`), not 25, because the runner gives curl a pipe on stdin and curl cannot
rewind it after the 401; fix in BL-1143. Case 4001 (`osx-arm64` only): curl exits 35 (`tlsv1 alert protocol
version`), not 101, because ECH needs TLS 1.3 and .NET's macOS server `SslStream` has none; ADR task BL-1144.
