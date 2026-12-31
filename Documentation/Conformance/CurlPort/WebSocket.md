# Phase 7 findings: WebSocket

What `CurlPortBesideUpstreamCurlOverWebSocketTests` in `Conformance/Surl.Conformance.CurlPort.UnitTests` found when
it ran every `ws` and `wss` conversation of `UpstreamCurlTalksToSurlOverWebSocketTests` through pinned
upstream curl and the pinned Curl port, each against its own fresh `surl` (ADR-0089, BL-585).

## Measured

| What | Pin |
| --- | --- |
| Curl port | commit `b2557fd96b629ff7d57a81b5d6ef4a82e68e9a99`; `win-x64` `curl.exe` SHA-256 `0231F0AB4D4A0FA7CC12E130453F32AE27A27F488C1C02D587058F314B307726` (`CurlPortBuilds.json`); `linux-x64` and `osx-arm64` built from the same commit |
| Upstream curl | the reference build of each platform; on Windows `0E773709C3A44DB47B88B71351D902027682ED87C3BD3821009E454BACCA8778` (curl 8.21.0, Schannel) |
| Surl | commit `1bff763882090e5b6f829950255cc59921ec100c` |
| Date | 2026-12-31 (BL-3207); `linux-x64` and `osx-arm64` in run [52937723326](https://github.com/StewartScottRogers/Surl/actions/runs/52937723326) of `curl-port-phase-7` |

## Result

20 cases on each of `win-x64`, `linux-x64` and `osx-arm64`: 20 agreements, no difference, no Surl defect.

Compared, per ADR-0089 decision 4: exit code, standard output, the `Refused WebSocket upgrade:` standard
error line of each refusal case, `surl`'s `-v` notes, and for every `ws` case the bytes each client sent:
its upgrade request and its frames, under ADR-0089 Amendment 2 (the `Sec-WebSocket-Key:` value as
`<websocket-key>`, each client frame unmasked with its masking key zeroed). The six `wss` cases compare
everything but the bytes inside TLS. For `File_WsWithOutput_WritesTheFilesBytesToTheOutputFile` the test
also compares the two runs' `-o` files byte for byte. The three echo cases run `surl` over an empty served folder
where the mirrored test starts it in memory; `--ws-echo` serves no file.

The rows of `PinnedLibcurlTalksToSurlOverWebSocketTests` (ADR-0071 Amendment 1) are measured in
[`Libcurl.md`](Libcurl.md).

## Findings

None. The test reads the first column of this table (ADR-0089 decision 5): a listed case must still show its
difference, and an unlisted case must agree.

| Phase 7 test | Mirrors | Finding |
| --- | --- | --- |
