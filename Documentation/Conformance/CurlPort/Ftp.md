# Phase 7 findings: FTP and FTPS

What `CurlPortBesideUpstreamCurlOverFtpTests` in `Conformance/Surl.Conformance.CurlPort.UnitTests` found when it
ran every FTP and FTPS conversation of `UpstreamCurlFetchesFromSurlOverFtpTests`,
`UpstreamCurlLogsInToSurlOverFtpTests` and `UpstreamCurlUploadsToSurlOverFtpTests` through pinned
upstream curl and the pinned Curl port, each against its own fresh `surl` (ADR-0089, BL-581).

## Measured

| What | Pin |
| --- | --- |
| Curl port | commit `b2557fd96b629ff7d57a81b5d6ef4a82e68e9a99`; `win-x64` `curl.exe` SHA-256 `0231F0AB4D4A0FA7CC12E130453F32AE27A27F488C1C02D587058F314B307726` (`CurlPortBuilds.json`); `linux-x64` and `osx-arm64` built from the same commit |
| Upstream curl | the reference build of each platform (`UpstreamCurlBuilds.json`); on Windows `0E773709C3A44DB47B88B71351D902027682ED87C3BD3821009E454BACCA8778` (curl 8.21.0, Schannel) |
| Surl | commit `1bff763882090e5b6f829950255cc59921ec100c` |
| Date | 2026-12-31 (BL-3207); `linux-x64` and `osx-arm64` in run [52937723326](https://github.com/StewartScottRogers/Surl/actions/runs/52937723326) of `curl-port-phase-7` |

## Result

43 cases on each of `win-x64`, `linux-x64` and `osx-arm64`: 43 agreements, no difference, no Surl defect.
The three listing twins the platform's `[OSCondition]` excludes are not executed.

not measurable on linux-x64: the cases under `[OSCondition(OperatingSystems.Windows)]` test Windows-only behaviour; the other platform's answer is pinned by its own `ConditionMode.Exclude` test where one exists, and that test is in the run (ADR-0089 Amendment 9).

not measurable on osx-arm64: the cases under `[OSCondition(OperatingSystems.Windows)]` test Windows-only behaviour; the other platform's answer is pinned by its own `ConditionMode.Exclude` test where one exists, and that test is in the run (ADR-0089 Amendment 9).

Compared, per ADR-0089 decision 4: exit code, standard output, the `curl: (N)` standard error line where
the mirrored test pins it, `surl`'s `-v` notes (without how a TLS connection ended, Amendment 1), the bytes each
client sent on the control connection (every `ftp://` case except the three explicit-TLS rows of
`Download_AccountOverExplicitTls_WritesTheFile` and the implicit `ftps://` case), and the stored file
for each upload case. Data connections go straight to the port `surl` announced and are not recorded.
Both runs' served files carry one fixed modification time, so `-I`'s `Last-Modified`, the long listing's
date and `MLSD`'s `modify` fact compare equal.

## Findings

None. The test reads the first column of this table (ADR-0089 decision 5): a listed case must still show its
difference, and an unlisted case must agree. A data-driven case is named `Method[data row]`.

| Phase 7 test | Mirrors | Finding |
| --- | --- | --- |
