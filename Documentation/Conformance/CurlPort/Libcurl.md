# Phase 7 findings: the libcurl rows

What the libcurl rows of Phase 7 (ADR-0089 decision 1 (c)) found when each step list of a pinned
upstream libcurl test ran through upstream's driver, calling the pinned `libcurl-4.dll`, and through the
Curl port's twin of that driver, calling the port's pinned managed `Libcurl`, each against its own fresh
`surl` (BL-597, BL-936, BL-937). The port's output is the thing measured, never an expected value (ADR-0003
decision 6).

| Family | Phase 7 test class | Mirrors | Upstream driver | Port twin |
| --- | --- | --- | --- | --- |
| WebSocket | `CurlPortLibcurlBesideUpstreamLibcurlOverWebSocketTests` | `PinnedLibcurlTalksToSurlOverWebSocketTests` | `Run-LibcurlWebSocketScript.cs` | `Run-CurlPortLibcurlWebSocketScript.cs` |
| RTSP | `CurlPortLibcurlBesideUpstreamLibcurlOverRtspTests` | `PinnedLibcurlTalksToSurlOverRtspTests` | `Run-LibcurlRtspScript.cs` | `Run-CurlPortLibcurlRtspScript.cs` |

The twins take the upstream drivers' command line and print the same one-line-per-call report. Each
compiles against the `Libcurl.dll` that `SURL_CURL_PORT_LIBCURL` names through
`CurlPortLibcurlReference.targets`, and checks that file's SHA-256 against `CurlPortBuilds.json`'s
`kind: "library"` pin before loading any of its types. Exit codes are the upstream drivers': 0 every step
ran, 1 perform failed, 2 malformed command line, 3 not pinned, 4 Inconclusive.

## Measured

| What | Pin |
| --- | --- |
| Curl port | commit `b2557fd96b629ff7d57a81b5d6ef4a82e68e9a99`, `Libcurl.dll` SHA-256 `71298CF198DD4313C248BE25A02E45067BBFB23B3AEE1255CAA04F9B560D209D` (`CurlPortBuilds.json`, `win-x64`, kind `library`) |
| Upstream libcurl | `libcurl-4.dll` SHA-256 `799F7EEFC3C9DA9C80EC5AEA221A02B3AFE2C5350C6B45FD5A4865E7E2D4E574`, `libcurl/8.21.0 Schannel` (`UpstreamCurlBuilds.json`) |
| Surl | commit `1bff763882090e5b6f829950255cc59921ec100c` |
| Date | 2026-12-31 (BL-3207), `win-x64` |

not measurable on linux-x64: upstream's static Linux and macOS builds carry no shared libcurl and `CurlPortBuilds.json` pins the port's `Libcurl.dll` for win-x64 only (ADR-0089 Amendment 9).

not measurable on osx-arm64: upstream's static Linux and macOS builds carry no shared libcurl and `CurlPortBuilds.json` pins the port's `Libcurl.dll` for win-x64 only (ADR-0089 Amendment 9).

## Result

### WebSocket

7 rows: 7 agreements, no difference, no Surl defect. Each row is one step list - text, binary, three
fragments, ping, close 1000, a 2 MiB message closed with 1009, and invalid UTF-8 closed with 1007 - run
against `surl ws://... --ws-echo` started in memory. Compared: the driver's exit code, its report line by line,
and `surl`'s `-v` notes. The mirrored test's own assertions are checked on upstream's run.

### RTSP

13 rows: 12 agreements, 1 port defect (finding 1 below), no Surl defect. The rows are DESCRIBE; SETUP over
interleaved TCP; SETUP, PLAY and three RECEIVEs; PAUSE, GET_PARAMETER and TEARDOWN after PLAY; OPTIONS and SETUP
after TEARDOWN; SETUP over UDP (461); PLAY on a made-up session (454); RECORD on a session set up to play (455);
RECORD with no login (401); GET_PARAMETER with a body (451); ANNOUNCE with uploads off (403) and on; and
SETUP, RECORD and TEARDOWN storing an empty recording - run with a 3-second timeout against `surl rtsp://...`
serving its 100-byte `clip.bin`. Compared: the driver's exit code, its report line by line, `surl`'s `-v` notes,
and the files `surl` stored. Session IDs, ports and the random RTP timestamp, SSRC and RTCP sender-report fields
are normalised.

The RTSP rows are not steady on a busy machine: in two of four runs on 2026-12-31, while other builds and tests were
running, one row failed because upstream's own run did not meet the mirrored assertion within the 3-second timeout
(a `RECEIVE` ending `CURLcode 28`, or no session ID). The row differed between runs, and the other two runs passed.

## Findings

The tests read the first column of this table (ADR-0089 decision 5): a listed row must still show its
port defect, and an unlisted row must agree.

| Phase 7 test | Mirrors | Finding |
| --- | --- | --- |
| `PlayThenReceive_ServedFile_DeliversItsBytesThenAnRtcpBye` | `PinnedLibcurlTalksToSurlOverRtspTests.PlayThenReceive_ServedFile_DeliversItsBytesThenAnRtcpBye` | [1](#1-the-ports-rtsp-receive-delivers-both-frames-at-once-and-loses-the-session) |

### 1. The port's RTSP RECEIVE delivers both frames at once and loses the session

- **Command line:** `Run-LibcurlRtspScript.cs --timeout 3000 rtsp://{surl}/clip.bin
  stream-uri:rtsp://{surl}/clip.bin transport:RTP/AVP/TCP;interleaved=0-1 SETUP PLAY RECEIVE RECEIVE RECEIVE`
  (the port's twin with the same arguments).
- **Exit code:** both 0.
- **First differing report line (line 5, the first `RECEIVE` after `PLAY`):** upstream delivers 1 interleaved call,
  the 116-byte RTP frame, with the session ID and CSeq counters still readable; the port delivers 2 calls, the
  116-byte RTP frame and the 40-byte RTCP sender report and BYE.
- **Later report lines:** upstream's second `RECEIVE` delivers the 40-byte frame and its third ends
  `CURLcode 28 (Timeout was reached)` with the session kept. The port's second and third both end
  `CURLcode 28`, with `session none` and both CSeq counters 0.
- **First differing surl note (line 2):** the port's `surl` notes a second exchange; upstream's does not.
- **Right behaviour:** libcurl 8.21.0's `CURLOPT_RTSP_REQUEST`
  (https://curl.se/libcurl/c/CURLOPT_RTSP_REQUEST.html) defines `CURL_RTSPREQ_RECEIVE` as reading the
  interleaved data the server sends on the existing RTSP connection (RFC 2326 section 10.12), and
  `CURLINFO_RTSP_SESSION_ID` and the CSeq infos keep the handle's session across requests. Upstream is right by
  ADR-0003 decision 6. Against port `74f3f45` the port's later `RECEIVE`s returned at once with `CURLcode 0`;
  they now time out as upstream's third does.
