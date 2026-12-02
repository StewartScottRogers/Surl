---
id: BL-2302
title: Finish a Cloud Storage upload only where the caller who opened it staged it
priority: Low
assignee: Claude
pipeline: feature
depends-on: []
touches: []
requirement: none
created: 2026-11-29
completed:
---
# BL-2302 — Finish a Cloud Storage upload only where the caller who opened it staged it

## Goal

A Cloud Storage resumable upload finishes only where the caller who opened it staged it.

## Context

Found during BL-2222: GcsUploadStaging and GcsJsonResumableUpload take the caller; check a different caller cannot finish another's upload.

## Acceptance criteria

- [ ] A test shows a second caller finishing a first caller's upload is refused.

## Notes

## Log

- 2026-11-29: Created.
- 2026-12-02: Backlog -> Doing.
