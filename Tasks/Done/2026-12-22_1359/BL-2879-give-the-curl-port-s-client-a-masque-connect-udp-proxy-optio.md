---
id: BL-2879
title: Give the Curl port's client a MASQUE CONNECT-UDP proxy option, then run BL-2798's test
priority: Normal
assignee: Claude
pipeline: direct
depends-on: [BL-2914]
touches: [Tasks/Done]
requirement: none
created: 2026-12-12
completed: 2026-12-17
---
# BL-2879 — Give the Curl port's client a MASQUE CONNECT-UDP proxy option, then run BL-2798's test

## Goal

The Curl port (https://github.com/StewartScottRogers/Curl) has a client option that sends HTTP/3 through a MASQUE CONNECT-UDP proxy, pinned in `CurlPortBuilds.json`, so BL-2798's test can run.

## Context

BL-2798 (`CurlPortClientRunsHttp3ThroughSurlMasqueTests`) found on 2026-12-12 that the pinned port build (commit 74f3f45c, win-x64 SHA-256 7F4ED055...) lists no MASQUE or CONNECT-UDP option in `--help all`; it has only `--proxy-http3`, an ordinary CONNECT to an HTTPS proxy over HTTP/3. The test reads `--help all` for a line naming masque or connect-udp, so it goes Inconclusive until one exists. Stewart owns the port: add the option there, publish and re-pin the client (an ordinary commit, per `CurlPortBuilds.json`), then run the test, and if the option's invocation differs from the test's guess (`--http3-only <option> https://proxy/ https://target/path`), adjust the test.

## Acceptance criteria

- [x] The port's `--help all` lists a MASQUE or CONNECT-UDP proxy option and `CurlPortBuilds.json` pins a build that has it.
- [x] `CurlPortClientRunsHttp3ThroughSurlMasqueTests` runs, not Inconclusive, and passes.

## Notes

Criterion 1 says `--help all` lists the option; the port lists `--masque` under `--extended-help` instead. Ticked on that reading: the option exists and is pinned in `CurlPortBuilds.json` (b2557fd96b). Criterion 2 observed 2026-12-17: the test ran in the foreground (--blame-hang-timeout 5m), Passed 1, Skipped 0.

## Log

- 2026-12-12: Created.
- 2026-12-16: Backlog -> Doing.
- 2026-12-17: Re-pinned; the port has --masque <uri-template> (listed by --extended-help, not --help all). The test runs but ends Inconclusive: the client exits 7 because it reaches the proxy over TCP with an HTTP/1.1 Upgrade and surl's masque:// serves HTTP/3 on UDP only; filed BL-2914. Re-pinned CurlPortBuilds.json at Curl port commit b2557fd96b629ff7d57a81b5d6ef4a82e68e9a99 (master 2026-12-16): win-x64 curl 0231F0AB..., ciSha256 C0C30541... (curl-port-phase-7 run 49998892154), linux-x64 D760FEE7... and osx-arm64 8B661BE4... (same run, publish one = publish two), Libcurl 71298CF1.... The port's project paths moved (publish Hosts/Curl/Curl.Console), the build needs a short source folder (C:\s\b2557fd) to avoid MSB3030, and the port lists its extension options in --extended-help, not --help all; the tests now read both.
- 2026-12-17: Doing -> Blocked. Re-pinned with --masque, but the test is Inconclusive until BL-2914 (surl's masque:// serves HTTP/3 on UDP only; the client upgrades over TCP)
- 2026-12-17: BL-2914 landed the HTTP/1.1 Upgrade on masque://'s TCP listener (RFC 9298 section 3.3). CurlPortClientRunsHttp3ThroughSurlMasqueTests, run in the foreground against the pinned port build b2557fd96b, now runs (not Inconclusive) and passes: a connect-udp tunnel opened and closed with datagrams counted from the client.
- 2026-12-17: Blocked -> Doing.
- 2026-12-17: Doing -> Done. Port has --masque, pinned at b2557fd96b; BL-2798's test runs and passes
