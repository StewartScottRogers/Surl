---
id: BL-2934
title: Make release.yml's pack job check the packages' symbols and Source Link, attach the .snupkg files and push them to nuget.org
priority: Normal
assignee: Claude
pipeline: direct
depends-on: [BL-2922, BL-2923, BL-2924, BL-2930]
touches: [.github/workflows/release.yml, DOWNLOAD.md]
requirement: NFR-021
created: 2026-12-17
completed:
---
# BL-2934 — Make release.yml's pack job check the packages' symbols and Source Link, attach the .snupkg files and push them to nuget.org

## Goal

The `pack` job of `release.yml` fails when a package's PDBs, Source Link or repository commit are wrong, and a tag's release attaches and pushes `.snupkg` files beside the three `.nupkg` files.

## Context

ADR-0229 decisions 3 and 5; requirement items 2, 5 and 8. Edit `.github/workflows/release.yml` and `DOWNLOAD.md` only. In the `pack` job: apply the switch change BL-2922 recorded under its Notes (the `AllowedReferenceRelatedFileExtensions=.none` flag drops PDBs from the Surl.Console pack if BL-2922 found so); add steps after `Check the packages` running `pwsh ./Test-NuGetSymbolPackages.ps1 -PackageDirectory nupkg -Version $VERSION` and `pwsh ./Test-SourceLinkInPackages.ps1 -PackageDirectory nupkg -Version $VERSION -Commit $GITHUB_SHA`; upload the `.snupkg` files in the `nuget-packages` artifact (the `path` of the existing upload step). In the `release` job: add the three `.snupkg` to the `sha256sum` line, so a missing one fails there; `gh release create dist/*` already attaches them. nuget.org: confirm in https://learn.microsoft.com/en-us/nuget/create-packages/symbol-packages-snupkg whether `dotnet nuget push X.nupkg` also pushes `X.snupkg` found beside it; if it does not, add `dotnet nuget push "$id.$version.snupkg" ... --skip-duplicate` after each package's push, in the same loop. Add `-FetchOne` to the Source Link step only in the `release` job, after the tag exists on GitHub, running before the nuget.org push so a bad mapping stops the push. Dry run: `dispatch-workflow.ps1 -Id <this task> -Workflow release.yml -Ref factory/phase-1`, park in Blocked with "Waiting for run:<id> (release.yml)".

## Acceptance criteria

- [ ] In a release.yml dry run the `pack` job runs both scripts, and they pass (run id and step conclusions in the Log); the `nuget-packages` artifact holds three `.nupkg` and three `.snupkg`.
- [ ] The `release` job's checksum step lists the three `.snupkg`, and `gh release create` still gets them from `dist/*`.
- [ ] The nuget push loop pushes symbols (either natively by `.nupkg` or by its own `.snupkg` push); the Log quotes the NuGet doc line that decided it.
- [ ] A deliberate failure of each script (in a scratch branch run or by local reproduction with the pack output) fails the job before upload, shown by the local command and exit code.
- [ ] `DOWNLOAD.md` says what the `.snupkg` files are and that Visual Studio and `dotnet` find them on nuget.org's symbol server.

## Log

- 2026-12-17: Created.
- 2026-12-17: Backlog -> Doing.
