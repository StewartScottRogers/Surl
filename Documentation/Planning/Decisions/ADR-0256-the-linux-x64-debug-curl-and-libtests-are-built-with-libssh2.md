# ADR-0256 — The linux-x64 Debug curl and libtests are built with libssh2, so the SFTP libtest cases can run

- **Status:** Accepted
- **Date:** 2026-12-31
- **Decided by:** Claude under Stewart's delegation (root `CLAUDE.md`, "Decisions"), in BL-3225
  (gap finding GF-0013). The libssh2 1.11.1 source tarball was downloaded from libssh2.org; no curl
  build was downloaded.
- **Amends:** [ADR-0173](ADR-0173-a-debug-upstream-curl-8-21-0-build-from-source-for-the-http-2-and-http-3-test-cases-that-need-one.md)
  decision 2 (the libraries), and with it
  [ADR-0174](ADR-0174-how-upstream-libtest-programs-are-built-pinned-and-run-by-the-conformance-runner.md),
  whose programs link that build's libcurl. Replaces the Debug hashes of
  [ADR-0255](ADR-0255-re-pin-musl-in-both-source-built-upstream-curl-builds-after-alpine-dropped-1-2-5-r13.md).

## Context

Upstream cases 582 and 583 are libtest programs that transfer over SFTP. The linux-x64 Debug build
was configured `--without-libssh2`, so its libcurl had no `sftp` and both cases were skipped
`protocol-missing:sftp`, although surl serves SFTP.

## Decision

1. `Build-DebugUpstreamCurl.ps1` builds libssh2 1.11.1 (the version the reference builds report) as a
   static library over the OpenSSL it already builds, from a tarball pinned by SHA-256
   `9954CB54C4F548198A7CBEBAD248BDC87DD64BD26185708A294B2B50771E3769`, and configures curl
   `--with-libssh2`. `curl -V` now lists `libssh2/1.11.1`, `scp` and `sftp`.
2. `UpstreamCurlBuilds.json` is re-pinned from two clean builds that agreed:
   - Debug curl: `041F726D4537BED855167465C80E311D8DEF4FBACE7DC2EBC3332F9C6838B667`
   - `libtests`: `2B6159A7C05BCF7839B18C38B614C4033B3A8DE243A879185B45B84FF39476CA`
3. The verdicts on 582, 583 and the Debug cases come from CI's Linux run of the upstream test cases;
   the passing list and pass rate change only from such a run.

## Consequences

- Cases that list `Debug` and use `scp` or `sftp` now run with the Debug build too.
