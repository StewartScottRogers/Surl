# Phase 7 findings: HTTP/3

The Curl port measured beside pinned upstream curl against a live `surl --http3` (ADR-0089), by
`Conformance/Surl.Conformance.CurlPort.UnitTests/CurlPortBesideUpstreamCurlOverHttp3Tests.cs` (BL-590). It mirrors
every test of `UpstreamCurlFetchesFromSurlOverHttp3Tests` (BL-385): `--http3-only`, `--http3`, and the
`Alt-Svc` header over TCP. Upstream curl is right (ADR-0003 decision 6).

## What was measured

- **Curl port:** commit `b2557fd96b629ff7d57a81b5d6ef4a82e68e9a99` (`CurlPortBuilds.json`). `win-x64` `curl.exe` SHA-256
  `0231F0AB4D4A0FA7CC12E130453F32AE27A27F488C1C02D587058F314B307726`; its `--version` names `HTTP2` and `HTTP3`.
  `linux-x64` and `osx-arm64` are built from the same commit by the run below.
- **Surl:** commit `1bff763882090e5b6f829950255cc59921ec100c`.
- **Date and runs:** 2026-12-31 (BL-3207); `win-x64` on a developer machine, `linux-x64` and `osx-arm64` in run
  [52937723326](https://github.com/StewartScottRogers/Surl/actions/runs/52937723326) of `curl-port-phase-7`.
- **Upstream curl:** the build the mirrored test runs on each platform; on Windows the static OpenSSL build
  `589C8E4D297B4831C82ADF0261FC1CA57CE59D663B91B4106D2EE7DFF3972648` (ADR-0082 decision 1).

Request bytes are not compared: HTTP/3 travels over QUIC, which is UDP and encrypted.

## Results

| Platform | Cases compared | Agreements | Differences | Not executed |
| --- | ---: | ---: | ---: | ---: |
| `win-x64` | 13 | 12 | 1 | 0 |
| `linux-x64` | 13 | 12 | 1 | 0 |
| `osx-arm64` | 13 | 12 | 1 | 0 |

Both findings measured at port `74f3f45` are gone: the port speaks HTTP/3 (finding 1) and negotiates HTTP/2 over
TCP when the server also advertises `h3` (finding 2). One case still differs, in its error line (finding 3).

## Findings

The test reads the first column of each table (ADR-0089 decision 5); a heading that names a platform in
parentheses applies on that platform alone.

### Findings (win-x64)

| Test | Mirrors | Finding |
| --- | --- | --- |
| `GetWithHttp3Only_Http3Off_FailsToConnect` | `UpstreamCurlFetchesFromSurlOverHttp3Tests.GetWithHttp3Only_Http3Off_FailsToConnect` | [3](#3-the-error-line-for-http3-only-against-a-server-without-http3) |

### Findings (linux-x64)

| Test | Mirrors | Finding |
| --- | --- | --- |
| `GetWithHttp3Only_Http3Off_FailsToConnect` | `UpstreamCurlFetchesFromSurlOverHttp3Tests.GetWithHttp3Only_Http3Off_FailsToConnect` | [3](#3-the-error-line-for-http3-only-against-a-server-without-http3) |

### Findings (osx-arm64)

| Test | Mirrors | Finding |
| --- | --- | --- |
| `GetWithHttp3Only_Http3Off_FailsToConnect` | `UpstreamCurlFetchesFromSurlOverHttp3Tests.GetWithHttp3Only_Http3Off_FailsToConnect` | [3](#3-the-error-line-for-http3-only-against-a-server-without-http3) |

### 3. The error line for --http3-only against a server without HTTP/3

- **Command line:** `curl -sS -k --http3-only {surl}/hello.txt` against `surl` started without `--http3`.
- **`win-x64`, a port difference:** both exit (56). Upstream writes
  `curl: (56) Failed to connect to 127.0.0.1:<port> after <n> ms: Failure when receiving data from the peer`; the port
  writes `curl: (56) QUIC: recvfrom() unexpectedly returned -1 (errno=10054; Connection was reset)`.
- **`linux-x64` and `osx-arm64`, not a port difference:** both exit (7) with
  `curl: (7) Failed to connect to 127.0.0.1:<port> after <n> ms: Could not connect to server`; only the elapsed
  milliseconds differ (2 against 7 and 17). The comparison does not yet leave that number out, which ADR-0089
  decision 4 says of timing, so the case is listed there to keep the test true of the code; it can agree on a run
  where the two numbers match.
