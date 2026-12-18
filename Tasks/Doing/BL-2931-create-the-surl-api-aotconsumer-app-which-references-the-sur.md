---
id: BL-2931
title: Create the Surl.Api.AotConsumer app, which references the Surly.Surl.Api package and runs a server
priority: Normal
assignee: Claude
pipeline: direct
depends-on: [BL-2919, BL-2921]
touches: [Application/Surl.Api.AotConsumer]
requirement: NFR-021
created: 2026-12-17
completed:
---
# BL-2931 — Create the Surl.Api.AotConsumer app, which references the Surly.Surl.Api package and runs a server

## Goal

`Application/Surl.Api.AotConsumer` is a console program that consumes only the packed `Surly.Surl.Api` NuGet package, published with `PublishAot=true`, and starts a Surl server in memory, talks to it, and exits 0 when the answer is right.

## Context

ADR-0229 decision 2 and requirement item 6. Read `Application/Surl.Api/README.md`, `Application/Surl.Api.UnitTests` and ADR-0099 for the API's entry point (start on port 0, in-memory, many instances, stores seeded before a test), and write the smallest program that proves the library works from native code: start an HTTP server on `127.0.0.1:0`, seed one scripted route (ADR-0201; `SurlServerOptions.Seeds`, or whatever Surl.Api offers today), GET it with `System.Net.Http.HttpClient`, check status, headers and body, stop the server, print `AotConsumer ok` and return 0, otherwise print what differed to stderr and return 1. Also have it run one in-memory store reset and read the event stream for the exchange, so more than one feature is touched.

Isolation: the folder carries its own `Directory.Build.props` and `Directory.Packages.props` (both empty `<Project />` files, so nothing from the repository root applies and the repository's rule that production projects document every member and have a unit-tests twin is not triggered), a `nuget.config` with `<clear />` and one source `packages-local` (a folder next to the project, gitignored: add `Application/Surl.Api.AotConsumer/packages-local/` and `bin/`/`obj/` entries to `.gitignore` if not covered), and a `PackageReference` to `Surly.Surl.Api` whose version comes from the `$(SurlApiVersion)` MSBuild property (no default; the build fails with a message saying to pass it). The project file sets `OutputType=Exe`, `TargetFramework=net10.0`, `PublishAot=true`, `InvariantGlobalization=true`, `TreatWarningsAsErrors=true`, `Nullable=enable`, and is not added to `Surl.slnx`. Because it is outside the solution, run the whole fast suite once to see whether any repository-scanning test (for example a test that lists every csproj under `Application`) reacts to it, and fix the test's exclusion if so (name the file in the Log).

## Acceptance criteria

- [ ] After `dotnet pack Application/Surl.Api -c Release -p:Version=0.0.0-consumer -p:BundledProjectReferencesPrivateAssets=all -o Application/Surl.Api.AotConsumer/packages-local`, `dotnet publish Application/Surl.Api.AotConsumer -c Release -r win-x64 -p:SurlApiVersion=0.0.0-consumer -p:PublishAot=true` succeeds with 0 warnings and 0 errors (last lines of output in the Log).
- [ ] Running the published executable exits 0 and prints `AotConsumer ok`; changing the seeded body in the program to the wrong text (try, then revert) makes it exit 1 with the difference on stderr.
- [ ] The csproj has a `PackageReference` and no `ProjectReference`, and without `-p:SurlApiVersion` the build fails with the named message.
- [ ] `Surl.slnx` is unchanged, `dotnet build Surl.slnx -warnaserror` is clean, and the fast tests of the projects `Get-AffectedProjects.ps1` names pass.
- [ ] `git status` shows no `packages-local`, `bin` or `obj` content staged.

## Log

- 2026-12-17: Created.
- 2026-12-17: Backlog -> Doing.
