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
completed: 2026-12-17
---
# BL-2934 — Make release.yml's pack job check the packages' symbols and Source Link, attach the .snupkg files and push them to nuget.org

## Goal

The `pack` job of `release.yml` fails when a package's PDBs, Source Link or repository commit are wrong, and a tag's release attaches and pushes `.snupkg` files beside the three `.nupkg` files.

## Context

ADR-0229 decisions 3 and 5; requirement items 2, 5 and 8. Edit `.github/workflows/release.yml` and `DOWNLOAD.md` only. In the `pack` job: apply the switch change BL-2922 recorded under its Notes (the `AllowedReferenceRelatedFileExtensions=.none` flag drops PDBs from the Surl.Console pack if BL-2922 found so); add steps after `Check the packages` running `pwsh ./Test-NuGetSymbolPackages.ps1 -PackageDirectory nupkg -Version $VERSION` and `pwsh ./Test-SourceLinkInPackages.ps1 -PackageDirectory nupkg -Version $VERSION -Commit $GITHUB_SHA`; upload the `.snupkg` files in the `nuget-packages` artifact (the `path` of the existing upload step). In the `release` job: add the three `.snupkg` to the `sha256sum` line, so a missing one fails there; `gh release create dist/*` already attaches them. nuget.org: confirm in https://learn.microsoft.com/en-us/nuget/create-packages/symbol-packages-snupkg whether `dotnet nuget push X.nupkg` also pushes `X.snupkg` found beside it; if it does not, add `dotnet nuget push "$id.$version.snupkg" ... --skip-duplicate` after each package's push, in the same loop. Add `-FetchOne` to the Source Link step only in the `release` job, after the tag exists on GitHub, running before the nuget.org push so a bad mapping stops the push. Dry run: `dispatch-workflow.ps1 -Id <this task> -Workflow release.yml -Ref factory/phase-1`, park in Blocked with "Waiting for run:<id> (release.yml)".

## Acceptance criteria

- [x] In a release.yml dry run the `pack` job runs both scripts, and they pass (run id and step conclusions in the Log); the `nuget-packages` artifact holds three `.nupkg` and three `.snupkg`.
- [x] The `release` job's checksum step lists the three `.snupkg`, and `gh release create` still gets them from `dist/*`.
- [x] The nuget push loop pushes symbols (either natively by `.nupkg` or by its own `.snupkg` push); the Log quotes the NuGet doc line that decided it.
- [x] A deliberate failure of each script (in a scratch branch run or by local reproduction with the pack output) fails the job before upload, shown by the local command and exit code.
- [x] `DOWNLOAD.md` says what the `.snupkg` files are and that Visual Studio and `dotnet` find them on nuget.org's symbol server.

## Log

- 2026-12-17: Created.
- 2026-12-17: Backlog -> Doing.
- 2026-12-17: release.yml: pack step for Surl.Console no longer passes AllowedReferenceRelatedFileExtensions=.none (kept on the publish steps, BL-2930); new pack steps run Test-NuGetSymbolPackages.ps1 and Test-SourceLinkInPackages.ps1 (-Commit $GITHUB_SHA) after "Check the packages" (a non-zero exit fails the job before upload); nuget-packages artifact now uploads nupkg/*.nupkg and nupkg/*.snupkg; both scripts added to the pull_request paths; Checksums lists the three .snupkg (30 files: 24 archives + 3 nupkg + 3 snupkg, comments recounted); release job gained a checkout and a -FetchOne Source Link step after the release exists and before the nuget.org login/push. Also fixed a literal "\n" that sat inside the Checksums comment.
- 2026-12-17: Dry run release.yml run 50209836313 on factory/bl2934-release-dry-run: Pack job success; steps Check the packages' symbols and Check the packages' Source Link both success. Output: SYMBOL PACKAGES OK (Api 98 DLL/PDB pairs, Console 99, Mcp 101) and SOURCE LINK PASSED (Api 98 PDBs, Console 98, Mcp 100, commit 6f879926585c7a806064be1501ed82e769729591). The nuget-packages artifact holds 3 .nupkg and 3 .snupkg.
- 2026-12-17: Deliberate failures by local reproduction with a pack: Console packed with the old .none switch, Test-NuGetSymbolPackages.ps1 exit 1 "every Surl DLL has a PDB: ...Surl.Authentication.UnitLibrary.dll in Surly.Surl.Console has no ...pdb in the .snupkg."; Test-SourceLinkInPackages.ps1 -Commit cccc... exit 1 "the .nuspec <repository> commit is 'd54beaeec...', not cccc...". Each step is its own pwsh step, so exit 1 fails the job before upload.
- 2026-12-17: nuget.org push. Microsoft Learn, "symbol-packages-snupkg": "You can also push both primary and symbol packages at the same time using the below command. Both .nupkg and .snupkg files need to be present in the current folder. nuget push MyPackage.nupkg ... MyPackage.nupkg will be published first, followed by MyPackage.snupkg." So the .nupkg push sends the sibling .snupkg. The loop also pushes each .snupkg by name with --skip-duplicate and lists both files first, so the log shows the symbol push (a duplicate of the automatic one, or the only one when a rerun skipped the .nupkg). NOT proven by the dry run (it publishes nothing and the release and push steps do not run): the real nuget.org symbol push, the Checksums step with the .snupkg, the -FetchOne step in the release job and the release job's checkout need the next real release to confirm; check that its push step output shows both .snupkg pushes and that symbols appear on nuget.org.
- 2026-12-17: DOWNLOAD.md says what the .snupkg files are and that Visual Studio and dotnet find them on nuget.org's symbol server. Build -warnaserror clean; fast suite 106 projects Passed, none Failed.
- 2026-12-17: Doing -> Done. release.yml pack job checks package symbols and Source Link, attaches and pushes .snupkg files; dry run 50209836313 green
