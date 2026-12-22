---
id: BL-2806
title: Pin pinned upstream curl's requests against the ODoH configs and target
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2732, BL-2734]
touches: [Conformance/Surl.Conformance.UnitTests/UpstreamCurlFetchesSurlObliviousDohConfigsTests.cs]
requirement: none
created: 2026-12-11
completed: 2026-12-12
---
# BL-2806 — Pin pinned upstream curl's requests against the ODoH configs and target

## Goal

An `Integration` test shows pinned upstream curl 8.21.0 fetching the ODoH configs from `surl` and posting a sealed query, with the request bytes measured first.

## Context

Source: ADR-0222 (oracle paragraph). Upstream curl has no `--odoh-*` and cannot seal a query, so the test computes the sealed query with the test-side HPKE client (BL-2731) and hands it to `curl -k -H "Content-Type: application/oblivious-dns-message" --data-binary @query.bin`. The configs are read with `curl -k -o configs.bin <url>/.well-known/odohconfigs`. Measure both with `Record-CurlExchange.ps1` before pinning any byte; the pinned build is in `UpstreamCurlBuilds.json`. The Curl port is never a client here (ADR-0210, kind B, `Integration` in the CurlPort project only).

## Acceptance criteria

- [x] The request bytes of both upstream curl calls are recorded with `Record-CurlExchange.ps1` and pinned in the test.
- [x] `UpstreamCurlFetchesSurlObliviousDohConfigsTests` is `[TestCategory("Integration")]`, Inconclusive when the pinned build is absent, and shows curl exiting 0 with the configs' bytes equal to the served `ObliviousDoHConfigs`, and the posted sealed query answered `200` with a response the test client opens.
- [x] `dotnet build -warnaserror` is clean, and the fast tests pass.

## Notes

Found 2026-12-12: nothing composes an ODoH target yet (`DnsOverHttpsHandler` takes one only through its constructor; the option is BL-2734's), so a started surl serves no configs for pinned curl to fetch. The task depended on BL-2732 alone; BL-2734 is added. Once it is Done, start surl with `--dns-transport https --self-signed --odoh-target` and seed zones, seal the query with the HPKE test client, and measure both curl calls with `Record-CurlExchange.ps1` first.

## Log

- 2026-12-11: Created.
- 2026-12-12: Backlog -> Doing.
- 2026-12-12: Doing -> Blocked. Needs BL-2734 (--odoh-target): nothing composes the ODoH target yet, so surl serves no configs for curl to fetch; depends-on corrected
- 2026-12-12: Blocked -> Doing. BL-2734 landed the ODoH options (43de44694)
- 2026-12-12: Doing -> Done. Pinned upstream curl 8.21.0's ODoH configs GET and sealed-query POST recorded and tested against surl (3 Integration tests)
