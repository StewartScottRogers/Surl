---
id: BL-2879
title: Give the Curl port's client a MASQUE CONNECT-UDP proxy option, then run BL-2798's test
priority: Normal
assignee: Claude
pipeline: direct
depends-on: []
touches: [Tasks/Done]
requirement: none
created: 2026-12-12
completed:
---
# BL-2879 — Give the Curl port's client a MASQUE CONNECT-UDP proxy option, then run BL-2798's test

## Goal

The Curl port (https://github.com/StewartScottRogers/Curl) has a client option that sends HTTP/3 through a MASQUE CONNECT-UDP proxy, pinned in `CurlPortBuilds.json`, so BL-2798's test can run.

## Context

BL-2798 (`CurlPortClientRunsHttp3ThroughSurlMasqueTests`) found on 2026-12-12 that the pinned port build (commit 74f3f45c, win-x64 SHA-256 7F4ED055...) lists no MASQUE or CONNECT-UDP option in `--help all`; it has only `--proxy-http3`, an ordinary CONNECT to an HTTPS proxy over HTTP/3. The test reads `--help all` for a line naming masque or connect-udp, so it goes Inconclusive until one exists. Stewart owns the port: add the option there, publish and re-pin the client (an ordinary commit, per `CurlPortBuilds.json`), then run the test, and if the option's invocation differs from the test's guess (`--http3-only <option> https://proxy/ https://target/path`), adjust the test.

## Acceptance criteria

- [ ] The port's `--help all` lists a MASQUE or CONNECT-UDP proxy option and `CurlPortBuilds.json` pins a build that has it.
- [ ] `CurlPortClientRunsHttp3ThroughSurlMasqueTests` runs, not Inconclusive, and passes.

## Notes

## Log

- 2026-12-12: Created.
- 2026-12-16: Backlog -> Doing.
