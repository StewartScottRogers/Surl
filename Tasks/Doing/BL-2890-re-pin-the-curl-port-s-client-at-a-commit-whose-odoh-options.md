---
id: BL-2890
title: Re-pin the Curl port's client at a commit whose ODoH options honour -k and --cacert, then run BL-2737's test
priority: Normal
assignee: Claude
pipeline: direct
depends-on: []
touches: [Tasks/Done]
requirement: none
created: 2026-12-12
completed:
---
# BL-2890 — Re-pin the Curl port's client at a commit whose ODoH options honour -k and --cacert, then run BL-2737's test

## Goal

`CurlPortBuilds.json` pins a Curl port client whose `--odoh-proxy` and `--odoh-target` connections honour `-k` and `--cacert`, so BL-2737's test can run against `surl`'s throwaway certificate.

## Context

BL-2737 (`CurlPortClientResolvesThroughSurlObliviousDohTests`) found on 2026-12-12 that the pinned port build (commit 74f3f45c, 2026-11-16, win-x64 SHA-256 7F4ED055...) accepts `--odoh-proxy` and `--odoh-target` but verifies the target's certificate against the system store whatever `-k` or `--cacert` say: a surl target started with `--self-signed` (or with a `--cert` the system does not trust) has its handshake refused by the client, which exits 6 without sending a query. The same client fetched `/.well-known/odohconfigs` from the same listener with `-k` and succeeded. The port fixed this in BL-6389 (commit 8f0899efce, 2026-12-05, "route proxy and target connections through --resolve, --connect-to and the TLS trust options"); a managed build of the port's master (26589b3b43) with `-k` completed the configs fetch and the sealed query against `surl`'s target. Stewart owns the port: publish a client at a commit that includes BL-6389 and re-pin it for each platform (an ordinary commit, per `CurlPortBuilds.json`), then run the test; it is Inconclusive until then. The test needs no change unless the port's invocation differs (`-k --odoh-proxy https://proxy/odoh-proxy --odoh-target https://target/dns-query http://files.test:<port>/hello.txt`). The run with a working client has not happened yet, so its surl-side assertions (the target's `ObliviousDnsEvent` naming `files.test` with `NOERROR`, the proxy's with a `TargetHost` and no name, the file's bytes on standard output) are unproven.

## Acceptance criteria

- [ ] `CurlPortBuilds.json` pins a build of the port at or after commit 8f0899efce, on every platform it lists.
- [ ] `CurlPortClientResolvesThroughSurlObliviousDohTests` runs, not Inconclusive, and passes.

## Notes

## Log

- 2026-12-12: Created.
- 2026-12-16: Backlog -> Doing.
