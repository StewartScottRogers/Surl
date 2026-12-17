---
id: BL-2737
title: Run the Curl port's ODoH client against surl's ODoH proxy and target
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2734]
touches: [Conformance/Surl.Conformance.CurlPort.UnitTests/CurlPortClientResolvesThroughSurlObliviousDohTests.cs]
requirement: none
created: 2026-12-11
completed: 2026-12-17
---
# BL-2737 — Run the Curl port's ODoH client against surl's ODoH proxy and target

## Goal

An `Integration` test class runs the pinned Curl port client with `--odoh-proxy` and `--odoh-target` against `surl`'s proxy and target. It resolves a name from `surl`'s zones and fetches a file from `surl`'s HTTP listener at the resolved address.

## Context

Source: `Z:\repos\Surly\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`, item 15 (the repro command).

Oracle: ADR-0083's exception. DnsQuery is an extended server, so the Curl port's client, pinned by SHA-256 in `CurlPortBuilds.json`, may connect as a live client in `Integration` tests only. Its output is never an expected value. The test asserts what `surl` recorded (the event stream: the name asked, the answer sealed) and that the exchange completed, judged by RFC 9230. The existing classes in `Conformance/Surl.Conformance.CurlPort.UnitTests` (for example `CurlPortClientCallsMethodsOnSurlOverGrpcTests`) are the model.

## Acceptance criteria

- [x] `CurlPortClientResolvesThroughSurlObliviousDohTests` holds the case, `[TestCategory("Integration")]`, and passes with the pinned Curl port build present (Inconclusive when absent, as the other Curl port classes do).
- [x] The listener is `--dns-transport https --self-signed` with `--odoh-target --odoh-proxy --odoh-proxy-insecure`; the assertions include `ObliviousDnsEvent` (target: the name asked; proxy: the target host).
- [x] The assertions are on `surl`'s event stream and the served file's bytes, never on text the Curl port prints.
- [x] `dotnet build -warnaserror` is clean, and the fast tests pass.

## Notes

## Log

- 2026-12-11: Created.
- 2026-12-11: ADR-0222 decided the listener, options and event this test uses; criteria extended.
- 2026-12-12: Backlog -> Doing.
- 2026-12-12: Doing -> Blocked. Pinned Curl port client (74f3f45c) ignores -k/--cacert on its ODoH hops (fixed upstream in BL-6389, after the pin); test written, Inconclusive until BL-2890 (Stewart) re-pins the port
- 2026-12-17: Blocked -> Backlog. BL-2890 re-pinned the port at b2557fd96b; the test ran and passed in BL-2890's lane
- 2026-12-17: Backlog -> Doing.
- 2026-12-17: Doing -> Done. Verified against the re-pinned Curl port (b2557fd96b): the Integration test passes on Windows, asserting ObliviousDnsEvent for target and proxy and the served file bytes
