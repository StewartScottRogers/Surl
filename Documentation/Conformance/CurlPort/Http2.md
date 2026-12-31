# Phase 7 findings: HTTP/2

The Curl port measured beside pinned upstream curl against a live `surl` (ADR-0089), by
`Conformance/Surl.Conformance.CurlPort.UnitTests/CurlPortBesideUpstreamCurlOverHttp2Tests.cs` (BL-589). It mirrors
every test of `UpstreamCurlFetchesFromSurlOverHttp2Tests` (BL-371): prior knowledge and the `h2c` Upgrade
on `http`, and ALPN `h2` on `https`. Upstream curl is right (ADR-0003 decision 6).

## What was measured

- **Curl port:** commit `b2557fd96b629ff7d57a81b5d6ef4a82e68e9a99` (`CurlPortBuilds.json`). `win-x64` `curl.exe` SHA-256
  `0231F0AB4D4A0FA7CC12E130453F32AE27A27F488C1C02D587058F314B307726`; `linux-x64` and `osx-arm64` built from the same
  commit by the run below.
- **Surl:** commit `1bff763882090e5b6f829950255cc59921ec100c`.
- **Date and runs:** 2026-12-31 (BL-3207); `win-x64` on a developer machine, `linux-x64` and `osx-arm64` in run
  [52937723326](https://github.com/StewartScottRogers/Surl/actions/runs/52937723326) of `curl-port-phase-7`.
- **Upstream curl:** the build the mirrored class runs; on Windows the static OpenSSL build, SHA-256
  `589C8E4D297B4831C82ADF0261FC1CA57CE59D663B91B4106D2EE7DFF3972648` (curl 8.21.0, OpenSSL 4.0.1, nghttp2 1.69.0),
  since the reference build has no `HTTP2` feature (ADR-0081 decision 1).

On `http` the bytes each client sent are compared as decoded HTTP/2 frames, not byte for byte
(ADR-0089 amendment 4). On `https` they are TLS's and are not compared (decision 4).

## Results

| Platform | Cases compared | Agreements | Differences | Not executed |
| --- | ---: | ---: | ---: | ---: |
| `win-x64` | 15 | 15 | 0 | 0 |
| `linux-x64` | 15 | 15 | 0 | 0 |
| `osx-arm64` | 15 | 15 | 0 | 0 |

Both findings measured at port `74f3f45` are gone: the port offers `h2` by ALPN on `https` (finding 1), and no
longer resets stream 1 after a Digest 401 over prior knowledge (finding 2).

## Findings

None. The test reads the first column of this table (ADR-0089 decision 5): a listed case must still show its
difference, and an unlisted case must agree.

| Test | Mirrors | Finding |
| --- | --- | --- |
