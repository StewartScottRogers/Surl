---
id: BL-2529
title: Report serving, save and control endpoint failures to every host at stop
priority: High
assignee: Claude
pipeline: feature
depends-on: []
touches: [Application/Surl.Composition.UnitLibrary/ComposedServing.cs, Application/Surl.Composition.UnitLibrary/StoresSavedWhenDisposed.cs, Application/Surl.Composition.UnitLibrary/ComposedStores.cs, Application/Surl.Api/SurlServer.cs, Application/Surl.Mcp.UnitLibrary/StopServerTool.cs, Application/Surl.Mcp.UnitLibrary/RunningSurlServers.cs, Application/Surl.Composition.UnitTests, Application/Surl.Api.UnitTests, Application/Surl.Mcp.UnitTests, Application/Surl.Console.UnitTests, Documentation/Planning/Decisions]
requirement: none
created: 2026-12-10
completed:
---
# BL-2529 — Report serving, save and control endpoint failures to every host at stop

## Goal

A test, script or agent that stops Surl learns when serving crashed, when a store failed to save under
`--directory`, or when the control endpoint died, with the reason; and stopping always cleans up.

## Context

From the 2026-12-10 silent-failure audit (read from code; reproduce each with a test first):
1. `Surl.Api/SurlServer.cs:598-606` `StopServingAsync` returns only `outcome.ExitCode` and drops `outcome.Failure`
   (`ComposedServing.RunEngineAsync` ~295 turns a serving exception into `(125) Internal error: ...`); `DisposeAsync`
   discards it too. surl-mcp `StopServerTool.cs:47-57` reports `exit_code: 125` as a non-error result with no message.
2. `StoresSavedWhenDisposed.cs:15-18` with `ComposedServing.cs:144`: a failed store save under `--directory` is a warning
   line only; `surl` exits 0, `Surl.Api` (`options.Log` null -> `TextWriter.Null`, `SurlServer.cs:~533`) returns Ok, and
   `stop_server` reports success.
5. `ComposedServing.cs:237` `await Task.WhenAll(controlServing, feed); return outcome;` discards the control engine's
   failure, and a faulted `feed` (`FeedEventsAsync`) replaces the main outcome.
7. `Surl.Mcp.UnitLibrary/RunningSurlServers.cs:139-142` forgets a server before `await StopAsync(cancellationToken)`; a
   cancelled `stop_server` leaves listeners, the data-directory lock and the final save to process exit.
8. `SurlServer.cs:598-606` with `ExchangeRecordSubscriber` (~155): a faulted recorder pump rethrows in `StopRecordingAsync`
   and skips `StopCallbacks`, `composedServing.DisposeAsync()` and `stop.Dispose()`.

Decided by the coordinator under Stewart's delegation: a store that fails to save at stop makes the stop a failure,
`(23) Could not write <store folder>: <reason>` (exit `CouldNotWriteFile`), unless serving itself already failed, whose
outcome stands; record it as an ADR-0200 amendment and in the `--aihelp` exit-code guidance if its text changes.

## Acceptance criteria

- [ ] `Surl.Api` exposes the stop's failure text (a `SurlServer` member and/or an exception from `StopAsync`; choose and
      document), and surl-mcp's `stop_server` answers `isError` with the text when the stop failed. Tests for a serving crash.
- [ ] A store save failure at stop gives exit 23 with the reason on `surl`, the same failure through `Surl.Api` and
      surl-mcp; the other stores still save. Tests on each host.
- [ ] A control endpoint failure is written to the log with its reason and does not replace the main outcome; a faulted
      event feed cannot replace it either. Tests.
- [ ] `RunningSurlServers` stops a server to completion before forgetting it, even when the request is cancelled. Test.
- [ ] `SurlServer`'s stop and dispose release the serving, callbacks and lock even when the recorder pump faulted. Test.
- [ ] ADR-0200 amendment and any doc, README or `--aihelp` text naming the stop outcome match the code.
- [ ] `Measure-CodeQuality.ps1 -Library` reports 0 failing members for each of Surl.Composition.UnitLibrary, Surl.Api and
      Surl.Mcp.UnitLibrary.

## Log

- 2026-12-10: Created by the coordinator from the silent-failure audit (findings 1, 2, 5, 7, 8).
- 2026-12-10: Backlog -> Doing.
