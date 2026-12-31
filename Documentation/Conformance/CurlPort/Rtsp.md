# Phase 7 findings: RTSP

What `CurlPortBesideUpstreamCurlOverRtspTests` in `Conformance/Surl.Conformance.CurlPort.UnitTests` found when it
ran every RTSP conversation of `UpstreamCurlTalksToSurlOverRtspTests` (the tool rows of ADR-0074
decision 11) through pinned upstream curl and the pinned Curl port, each against its own fresh `surl`
(ADR-0089, BL-588).

## Measured

| What | Pin |
| --- | --- |
| Curl port | commit `b2557fd96b629ff7d57a81b5d6ef4a82e68e9a99`; `win-x64` `curl.exe` SHA-256 `0231F0AB4D4A0FA7CC12E130453F32AE27A27F488C1C02D587058F314B307726` (`CurlPortBuilds.json`); `linux-x64` built from the same commit |
| Upstream curl | the reference build of each platform; on Windows `0E773709C3A44DB47B88B71351D902027682ED87C3BD3821009E454BACCA8778` (curl 8.21.0, Schannel) |
| Surl | commit `1bff763882090e5b6f829950255cc59921ec100c` |
| Date | 2026-12-31 (BL-3207); `linux-x64` in run [52937723326](https://github.com/StewartScottRogers/Surl/actions/runs/52937723326) of `curl-port-phase-7` |

## Result

`win-x64` and `linux-x64`: 16 cases each, 16 agreements, no Surl defect. Finding RTSP-1 measured at port `74f3f45`
(the port did not answer an RTSP Digest challenge, three cases) is gone.

not measurable on osx-arm64: the osx-arm64 reference build (`04E0E69B...EEBF`, curl 8.21.0) lists no `rtsp`, so this family has no oracle there (ADR-0089 Amendment 9).

Compared, per ADR-0089 decision 4: exit code, standard output (with `-i`'s `Date:` value normalised),
the `-v` request lines `Options_MissingPathWithFieldsVerbose_Exits0AndSendsOptionsStar` asserts on,
`surl`'s `-v` notes, and the bytes each client sent on its RTSP connection, with `User-Agent:` and
Digest's `cnonce` and `response` normalised. `Options_AnyAuth_Exits0WithDigest`'s mirrored test asserts on
the `> Authorization: Digest ` standard error line, whose `cnonce` and `response` differ every run; that
line is not compared as standard error, and the same header is compared in the request bytes instead.

The rows of `PinnedLibcurlTalksToSurlOverRtspTests` (ADR-0074 Amendment 1) are measured in
[`Libcurl.md`](Libcurl.md).

## Findings

None. The test reads the first column of this table (ADR-0089 decision 5): a listed case must still show its
difference, and an unlisted case must agree.

| Phase 7 test | Mirrors | Finding |
| --- | --- | --- |
