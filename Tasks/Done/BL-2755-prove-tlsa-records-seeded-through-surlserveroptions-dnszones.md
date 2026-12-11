---
id: BL-2755
title: Prove TLSA records seeded through SurlServerOptions.DnsZones and start_server's dns_zones are served
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2754]
touches: [Application/Surl.Api.UnitTests/SurlServerTests.TlsaZones.cs, Application/Surl.Mcp.UnitTests/StartServerToolTests.cs]
requirement: none
created: 2026-12-11
completed: 2026-12-11
---
# BL-2755 — Prove TLSA records seeded through SurlServerOptions.DnsZones and start_server's dns_zones are served

## Goal

Tests show that a TLSA record by name reaches a DNS answer through each in-process host:
- a zone with a TLSA line given in `SurlServerOptions.DnsZones` is served to a TLSA query in process;
- the same zone given in `start_server`'s `dns_zones` is listed back with the record in presentation form.

## Context

Source: `Z:\repos\Surly\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`, item 19 ("and its C# and agent twins"). `SurlServerOptions.DnsZones` (ADR-0195) and `start_server`'s `dns_zones` (ADR-0158) exist already. BL-2754 taught the zone reader the type. No production code is expected to change. If a test shows otherwise, fix it in the host that fails, add that file to touches, and say so in Notes.

## Acceptance criteria

- [x] A new test in `SurlServerTests.TlsaZones.cs`, modelled on the `DnsZones` tests in `SurlServerTests.StartTimeSeeds.cs`, seeds a TLSA zone with `AreExtensionsTurnedOn = true`, sends a TLSA query through the fake listener, and reads the record's RDATA.
- [x] A test in `StartServerToolTests.cs` starts with that zone in `dns_zones`, and the zone store's list operation shows `TLSA 3 1 1 <hex>`.
- [x] `dotnet build -warnaserror` is clean, and the fast tests pass.

## Notes

## Log

- 2026-12-11: Created.
- 2026-12-11: Backlog -> Doing.
- 2026-12-11: Doing -> Done. TLSA proven through Surl.Api DnsZones and start_server dns_zones; tests only, no production change
