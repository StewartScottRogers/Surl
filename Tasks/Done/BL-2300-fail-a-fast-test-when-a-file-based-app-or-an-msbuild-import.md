---
id: BL-2300
title: Fail a fast test when a file-based app or an MSBuild import brings a package in
priority: Low
assignee: Claude
pipeline: direct
depends-on: []
touches: [Foundation/Surl.Protocol.Abstractions.UnitTests, Documentation/Product/Requirements.md]
requirement: NFR-007
created: 2026-11-29
completed: 2026-12-02
---
# BL-2300 — Fail a fast test when a file-based app or an MSBuild import brings a package in

## Goal

A fast test fails when a root file-based app names a package, or a project or shared MSBuild file imports a file that `PackageDependencyTests` does not read.

## Context

Found while working BL-2146 (2026-11-29). `PackageDependencyTests` in `Foundation/Surl.Protocol.Abstractions.UnitTests` reads `Surl.slnx`'s projects and the `.csproj`, `.props` and `.targets` files at the root and in the project folders. Two routes stay open: a `#:package` or `#:sdk` directive in a root `Run-*.cs` file-based app, and an `Import` whose target is outside those folders or has another extension. No such directive or import in a project exists today. No package is added.

## Acceptance criteria

- [x] A test fails when a `.cs` file at the repository root has a `#:package` or `#:sdk` directive, and a test feeds the detector such a line.
- [x] A test fails when a `.csproj`, or a `.props` or `.targets` file `PackageDependencyTests` reads, has an `Import` of a file it does not read, and a test feeds the detector in-memory XML with such an import.
- [x] NFR-007's status no longer says an imported file is not read, and says root file-based apps are checked, with the file's `Last updated` date that of the change.
- [x] `dotnet build Foundation/Surl.Protocol.Abstractions.UnitTests -warnaserror` is clean and the fast tests pass.

## Notes

- Decision: an `Import` whose path has a property (other than a leading `$(MSBuildThisFileDirectory)`) or a wildcard fails, as it cannot be resolved. `.shproj` files (Visual Studio shared projects, not built) are not checked for imports. No import exists today.

## Log

- 2026-11-29: Created.
- 2026-11-29: Renumbered from BL-2294 to BL-2300; an archived task holds BL-2294.
- 2026-12-02: Backlog -> Doing.
- 2026-12-02: Doing -> Done. Root file-based apps and unread MSBuild imports now fail PackageDependencyTests
