# ADR-0230 - The C# file-based apps sit in their own folder

- **Status:** Accepted
- **Date:** 2026-12-22
- **Decided by:** Stewart (asked for the scripts to be moved out of the repository root); the folder's name and
  contents decided by Claude under Stewart's delegation (root `CLAUDE.md`, "Decisions")
- **Amends:** [ADR-0079](ADR-0079-projects-are-grouped-in-category-folders.md) (adds a top-level folder that holds no
  project)
- **Oracle:** none. This moves files and adds no protocol behaviour, so no upstream curl run is involved.

## Context

Eight C# file-based apps (`dotnet run --file <app>.cs`) sat at the repository root among the solution's own files.
Nothing builds them with the solution, so nothing fails at build time when one is missing, and on 2026-12-21 six were
deleted by hand as clutter although `Record-CurlExchange.ps1` and the conformance tests run them.

## Decision

1. **`FileBasedApps/` holds every `Run-*.cs` app**: `Run-KerberosAcceptor.cs`, `Run-KerberosTestKdc.cs`,
   `Run-LibcurlRtspScript.cs`, `Run-LibcurlWebSocketScript.cs`, `Run-QuicInitialRecorder.cs`, `Run-TlsSrpRelay.cs` and
   the Curl port twins `Run-CurlPortLibcurlRtspScript.cs` and `Run-CurlPortLibcurlWebSocketScript.cs`. A twin stays
   beside its upstream driver because the tests derive its name from the driver's.
2. **`CurlPortLibcurlReference.targets` moves with them**, because only the two twins import it.
3. **The apps still run with the repository root as the working directory.** The libcurl drivers find
   `UpstreamCurlBuilds.json` and `CurlPortBuilds.json` there.
4. **`MSTestSettings.cs` stays at the root.** It is not an app: `Directory.Build.props` compiles it into the test projects.
5. **The package rule still covers them.** `PackageDependencyTests` checks every app in the folder, and any left at the
   root, for `#:package` and `#:sdk` directives, and reads the `.targets` file as a shared MSBuild file.

## Consequences

- An app names its projects with `#:project ../<category>/...`.
- Older ADRs and finished tasks name the apps by file name, and some say they are at the repository root. They keep the
  text that was true when they were written.

## Alternatives considered

- **Move only the six upstream apps.** Rejected: it separates each twin from its driver and leaves two of eight at the root.
- **Put each app beside the library it uses.** Rejected: an app under a project folder is compiled into that project by
  the SDK's default globs, and `Record-CurlExchange.ps1` would need a different path for each.
