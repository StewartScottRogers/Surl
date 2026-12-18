---
id: BL-2924
title: Write Test-SourceLinkInPackages.ps1, which checks Source Link and repository metadata in each package
priority: Normal
assignee: Claude
pipeline: direct
depends-on: [BL-2921, BL-2922]
touches: [Test-SourceLinkInPackages.ps1]
requirement: NFR-021
created: 2026-12-17
completed:
---
# BL-2924 — Write Test-SourceLinkInPackages.ps1, which checks Source Link and repository metadata in each package

## Goal

`Test-SourceLinkInPackages.ps1 -PackageDirectory <dir> -Version <v> -Commit <sha>` exits 0 only when every Surl PDB in each `.snupkg` carries Source Link JSON that maps to `https://raw.githubusercontent.com/StewartScottRogers/Surl/<sha>/*` and every `.nuspec` names that commit, and exits 1 naming the first failure.

## Context

Managed validation, ADR-0229 decision 3 ("Source Link works", requirement 8). PowerShell 7, repository root, same conventions as `Test-PublishedSurl.ps1`; reads archives with `System.IO.Compression` and PDBs with `System.Reflection.Metadata` (`MetadataReader.GetCustomDebugInformation`, GUID `CC110556-A091-4D38-9FEC-25AB9A351A6A` for Source Link JSON). The commit defaults to `git rev-parse HEAD`; release.yml passes `$GITHUB_SHA`. The repository is public, so with `-FetchOne` the script also downloads one mapped file (the first source document of `Surl.Api.pdb`, URL built from the JSON's mapping) with `Invoke-WebRequest` and compares its SHA-256 to the document hash stored in the PDB (`MetadataReader.Documents`, hash algorithm GUID given beside it); `-FetchOne` is for a tagged commit that exists on GitHub and is off by default. It also checks that `EmbedUntrackedSources` left no document unmapped: every document path in a Surl PDB is matched by a Source Link pattern (generated files from `obj/` excepted when embedded). `-SelfTest` runs the pattern-matching and JSON parsing over in-memory fixtures.

## Acceptance criteria

- [ ] Against the packages from BL-2920 to BL-2922 packed at the current commit, the script exits 0 and prints one `ok` per package.
- [ ] For each package it checks: the `.nuspec` `<repository>` has type `git`, the GitHub URL and `commit` equal to `-Commit`; each PDB has exactly one Source Link record; its JSON has a `documents` object whose every value is an `https://raw.githubusercontent.com/StewartScottRogers/Surl/<sha>/*` pattern with the given sha; every document in the PDB is matched.
- [ ] A package packed with `-p:PublishRepositoryUrl=false`, and a package whose PDB had its Source Link record removed, each exit 1 with a distinct message (shown in the Log); `-SelfTest` proves the same negatives without packing.
- [ ] `-FetchOne` against a commit already on GitHub (`origin/factory/phase-1`'s head) downloads one document and its SHA-256 equals the PDB's; a changed hash exits 1.
- [ ] Runs on Windows, Linux and macOS PowerShell 7 with nothing but the runtime and `git`.

## Log

- 2026-12-17: Created.
- 2026-12-17: Backlog -> Doing.
