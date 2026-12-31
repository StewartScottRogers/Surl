# Phase 7 findings: DICT, Gopher, TELNET, TFTP and MQTT

What `CurlPortBesideUpstreamCurlOverDictTests`, `CurlPortBesideUpstreamCurlOverGopherTests`,
`CurlPortBesideUpstreamCurlOverTelnetTests`, `CurlPortBesideUpstreamCurlOverTftpTests` and
`CurlPortBesideUpstreamCurlOverMqttTests` in `Conformance/Surl.Conformance.CurlPort.UnitTests` found when they ran
every conversation of `UpstreamCurlQueriesSurlOverDictTests`, `UpstreamCurlFetchesFromSurlOverGopherTests`,
`UpstreamCurlTalksToSurlOverTelnetTests`, `UpstreamCurlFetchesFromSurlOverTftpTests`,
`UpstreamCurlTalksToSurlOverMqttTests` and `UpstreamCurlLogsInToSurlOverMqttTests` through pinned upstream
curl and the pinned Curl port, each against its own fresh `surl` (ADR-0089, BL-584).

## Measured

| What | Pin |
| --- | --- |
| Curl port | commit `b2557fd96b629ff7d57a81b5d6ef4a82e68e9a99`; `win-x64` `curl.exe` SHA-256 `0231F0AB4D4A0FA7CC12E130453F32AE27A27F488C1C02D587058F314B307726` (`CurlPortBuilds.json`); `linux-x64` and `osx-arm64` built from the same commit |
| Upstream curl | the reference build of each platform; on Windows `0E773709C3A44DB47B88B71351D902027682ED87C3BD3821009E454BACCA8778` (curl 8.21.0, Schannel) |
| Surl | commit `1bff763882090e5b6f829950255cc59921ec100c` |
| Date | 2026-12-31 (BL-3207); `linux-x64` and `osx-arm64` in run [52937723326](https://github.com/StewartScottRogers/Surl/actions/runs/52937723326) of `curl-port-phase-7` |

## Result

26 cases on each of `win-x64`, `linux-x64` and `osx-arm64` (DICT 5, Gopher 3, TELNET 3, TFTP 6, MQTT 9):
26 agreements, no difference, no Surl defect.

| Family | Request bytes compared |
| --- | --- |
| DICT | Yes, every `dict://` connection |
| Gopher | Yes, every `gopher://` connection; the mirrored class runs no `gophers://` conversation |
| TELNET | No (ADR-0089 amendment 5) |
| TFTP | No: UDP (decision 4) |
| MQTT and MQTTS | Yes on `mqtt://`; no on `mqtts://` (TLS, decision 4) |

How the mirrored tests became cases:

- A mirrored test that runs curl more than once against one `surl` - an MQTT publish then a subscribe,
  a TFTP upload then a read - is one case per measured run, named `Method[publish]`, `Method[subscribe]`,
  `Method[upload]`, `Method[read]` and `Method[fresh]`. The run that only prepares the next is a set-up step
  run once through upstream curl (amendment 1), so both clients meet the same retained message or stored file.
- The restart cases start the second `surl` inside `CurlPortRunSetup.StartSurlAsync`: over the same data
  directory, or in memory afresh.
- `UploadThenRead_NoDirectory_…[fresh]` expects the exit code upstream curl gets reading a missing file
  from a `surl` over an empty directory, measured in the same test, as the mirrored test does.

What is normalised so the comparison is true:

- DICT's `CLIENT` line is curl's self-identification and is normalised like `User-Agent:`.
- An MQTT `CONNECT` carries the client identifier `curl` plus 8 random alphanumerics; the 8 characters are
  normalised.
- A Gopher menu names `surl`'s own listening port, not the recording relay's, so standard output has both
  ports replaced.
- TELNET request bytes are not compared: the order of curl's input and its option replies depends on when the
  server's options arrive, which is timing.

## Findings

None. The test reads the first column of this table (ADR-0089 decision 5): a listed case must still show its
difference, and an unlisted case must agree.

| Phase 7 test | Mirrors | Finding |
| --- | --- | --- |
