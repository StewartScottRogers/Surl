---
id: BL-3237
title: Run the osx-x64 release dry run only when release or build files change
priority: High
assignee: Claude
pipeline: direct
depends-on: []
touches: [.github/workflows/release.yml, Documentation/Planning/Decisions/ADR-0085-what-proves-the-native-surl-on-each-published-runtime-identifier.md, Documentation/Planning/Decisions/README.md, Documentation/Wiki/Glossary.md, Documentation/Wiki/Native-AOT-And-Debugging.md, Documentation/Product/Requirements.md]
requirement: none
created: 2027-01-01
completed: 2027-01-01
---
# BL-3237 — Run the osx-x64 release dry run only when release or build files change

## Goal

A pull request or push runs the osx-x64 release dry-run jobs only when release or build files changed; a tag release still builds and tests osx-x64.

## Context

Stewart approved this on 2027-01-01. The dry run is in `.github/workflows/release.yml`, whose `pull_request` paths are wider than release and build files.

## Acceptance criteria

- [x] The osx-x64 jobs are skipped on a dry run that changes no release or build file, and run on one that does.
- [x] A tag run still includes every osx-x64 job.
- [x] The workflow's header comment says which files count.

## Notes

- Release and build files: release.yml, .github/actions/**, the six Test-*.ps1 scripts release.yml runs, Application/Surl.Api.AotConsumer/**, UpstreamCurlBuilds.json, *.csproj, Surl.slnx, global.json, root Directory.Build.props/.targets and Directory.Packages.props.
- A `legs` job lists the matrices' legs and leaves out osx-x64 on a pull request changing none of them; tag, schedule and dispatch keep all. No release.yml job is a required check on master.
- The `legs` step was run locally with gh stubbed: a source-only change set gives no osx-x64 leg in any matrix, each kind of release or build file gives all six, and a non-pull-request run gives all six.
- Boxes 1 and 2 wait for a dispatched run that shows GitHub expands the four matrices. The leaving-out half cannot be dispatched (a run by hand always has osx-x64); the local run is its proof.

- 2027-01-01, factory closed: v1.0.1 was tagged on 337d1eb91 (Stewart: "yes, release Surl v1.0.1"); release run 53177458581 was still queued at close. After it ends: check the release files and the three nuget.org packages, update DOWNLOAD.md and README.md, and reply to Surly with the tag, commit and release address. This run's osx-x64 legs and run 53155497062 also bear on this task.
- 2027-01-01, resumed: dispatched run 53155497062 succeeded with all four matrices expanded, osx-x64 legs included; tag run 53177458581 (v1.0.1) lists every osx-x64 job. The leaving-out half rests on the local run of the legs step.

## Log

- 2027-01-01: Created.
- 2027-01-01: Backlog -> Doing.
- 2027-01-01: Doing -> Blocked. Waiting for run:53155497062 (release.yml)
- 2027-01-01: Blocked -> Doing.
- 2027-01-01: Doing -> Done. The osx-x64 release dry run runs only when release or build files change; a tag run keeps every osx-x64 job.
