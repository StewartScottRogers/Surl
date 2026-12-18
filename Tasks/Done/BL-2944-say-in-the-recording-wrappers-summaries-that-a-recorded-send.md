---
id: BL-2944
title: Say in the recording wrappers' summaries that a recorded send is not proof of delivery
priority: Normal
assignee: Claude
pipeline: docs
depends-on: []
touches: [Foundation/Surl.Core.UnitLibrary/RecordingConnection.cs, Foundation/Surl.Core.UnitLibrary/RecordingDatagramFlow.cs]
requirement: none
created: 2026-12-17
completed: 2026-12-17
---
# BL-2944 — Say in the recording wrappers' summaries that a recorded send is not proof of delivery

## Goal

The recording wrappers' XML docs say that a send is recorded before the write, so a recorded send does not prove delivery.

## Context

`Foundation/Surl.Core.UnitLibrary/RecordingConnection.cs` `WriteAsync` calls `log.BytesSent(bytes.Span)` and then `connection.WriteAsync`; a write that throws has already been reported as sent. Its `<returns>` ("completes once every byte has been handed to the transport") describes only the inner write. `RecordingDatagramFlow.cs` has the same order for its send. Confirm in the code, then document it; no behaviour change (the order is deliberate so a test that saw the bytes finds the event, as the summary already says).

## Acceptance criteria

- [x] `RecordingConnection.WriteAsync`'s summary says a write that throws or is cancelled has already been recorded as sent, so a recorded send is not proof the peer received it.
- [x] Its `<returns>` agrees (it faults with the inner write's failure, after the record).
- [x] `RecordingDatagramFlow`'s send summary says the same.
- [x] `dotnet build Foundation/Surl.Core.UnitLibrary -warnaserror` is clean.

## Log

- 2026-12-17: Created.
- 2026-12-17: Backlog -> Doing.
- 2026-12-17: Doing -> Done. Recording wrappers' summaries and returns now say a recorded send is not proof of delivery
