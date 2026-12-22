---
id: BL-2651
title: Build the PROPFIND multistatus answer for a served folder in Surl.WebDav (RFC 4918 sections 9.1 and 13)
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2650]
touches: [Protocols/Http/Surl.WebDav.UnitLibrary, Protocols/Http/Surl.WebDav.UnitTests, Surl.slnx, Foundation/Surl.Protocol.Abstractions.UnitTests/ProtocolIsolationTests.cs]
requirement: none
created: 2026-12-11
completed: 2026-12-11
---
# BL-2651 — Build the PROPFIND multistatus answer for a served folder in Surl.WebDav (RFC 4918 sections 9.1 and 13)

## Goal

`Protocols/Http/Surl.WebDav.UnitLibrary` reads a `PROPFIND` body (empty, `allprop`, `prop` or `propname`) and the `Depth` field. From the content store's view of a path, it writes the `207 Multi-Status` XML body with the properties ADR-0213 names.

## Context

Source: `Z:\repos\Surly\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`, item 14, the first slice of item 25. ADR-0213 (BL-2650) is the design.

Base class library only: `System.Xml` with `XmlReader` settings that refuse DTDs, so no external entity is read, and `XmlWriter`. Read folders and files through `Surl.Content`'s `ContentStore` view, which the library may reference.

Oracle: specification (ADR-0210).
- RFC 4918 section 9.1, and the examples in 9.1.3 to 9.1.5.
- Section 13 (Multi-Status).
- Section 15 (the live properties).
- Section 14 (XML elements).

Test bodies are written from those examples. `getlastmodified` is an RFC 9110 date, and `getetag` follows ADR-0213's ETag rule.

## Acceptance criteria

- [x] The project and its `.UnitTests` twin exist, are listed in `Surl.slnx` in ordinal order, have a `CLAUDE.md`, and have the library's `ProtocolIsolationTests` row as ADR-0213's amendment gives it.
- [x] `Depth: 0` on a folder lists the folder alone. `Depth: 1` lists it and each direct member, a folder with `<D:collection/>` and a file with `getcontentlength` (tests).
- [x] `allprop`, a named `prop` (with an unknown property answered in a `404` propstat) and `propname` each give the section 9.1 answer shape (tests).
- [x] A body with a DTD or malformed XML is a `400`-shaped result, never an exception, and no external entity is resolved (a test).
- [x] Hidden or unnameable entries are left out as `GET` would refuse them (a test).
- [x] `dotnet build -warnaserror` is clean, the fast tests pass, and the library is at 100% line and branch coverage.
- [x] The ETag formatter is in `Surl.Content` and both the answerer and `Surl.WebDav` call it (a test shows `getetag` equals `GET`'s `ETag`).

## Notes

## Log

- 2026-12-11: Created.
- 2026-12-11: ADR-0213 (BL-2650) decided; Surl.WebDav references Surl.Protocol.Abstractions and Surl.Content only and has no HttpRequest or HttpAnswer (WebDavRequest in, WebDavAnswer out); the ETag formatter moves from the answerer's private ETagOf into Surl.Content; creationdate is not served; limits: 1 MiB body, 10,000 members.
- 2026-12-11: Backlog -> Doing.

- 2026-12-11: Built Surl.WebDav (PropfindAnswerer, body reader, multistatus writer, Depth, href), ETag formatter now ContentFileStatus.StrongETag in Surl.Content used by the answerer and getetag; 100% line and branch, 63 tests. getetag equals StrongETag, which GET's ETag calls (the Http ETag tests pin the format).
- 2026-12-11: Doing -> Done. PROPFIND multistatus answer built in Surl.WebDav; 100% coverage
