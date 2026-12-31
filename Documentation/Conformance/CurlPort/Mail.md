# Phase 7 findings: SMTP, IMAP and POP3

What the Curl port does against `surl` over `smtp`, `smtps`, `imap`, `imaps`, `pop3` and `pop3s`
(with `STARTTLS` and `STLS`), measured beside pinned upstream curl as
[ADR-0089](../../Planning/Decisions/ADR-0089-how-phase-7-measures-the-curl-port-against-surl-beside-pinned-upstream-curl.md)
decides, by `Conformance/Surl.Conformance.CurlPort.UnitTests/CurlPortBesideUpstreamCurlOverMailTests.cs`.
Upstream curl is right (ADR-0003 decision 6).

## Measured

| What | Value |
| --- | --- |
| Curl port | commit `b2557fd96b629ff7d57a81b5d6ef4a82e68e9a99`; `win-x64` `curl.exe` SHA-256 `0231F0AB4D4A0FA7CC12E130453F32AE27A27F488C1C02D587058F314B307726` (`CurlPortBuilds.json`); `linux-x64` and `osx-arm64` built from the same commit |
| Upstream curl | the reference build of each platform; on Windows `0E773709C3A44DB47B88B71351D902027682ED87C3BD3821009E454BACCA8778` (curl 8.21.0, Schannel) |
| Surl | commit `1bff763882090e5b6f829950255cc59921ec100c` |
| Date | 2026-12-31 (BL-3207); `linux-x64` and `osx-arm64` in run [52937723326](https://github.com/StewartScottRogers/Surl/actions/runs/52937723326) of `curl-port-phase-7` |

## Result

121 cases on each of `win-x64`, `linux-x64` and `osx-arm64`: every one agrees. Exit code, standard output, the
standard error lines each mirrored test asserts on, `surl`'s notes, the request bytes of every plaintext connection
and the messages the stopped `surl`'s mail store holds are equal after normalisation.

## How the family is compared

Each Phase 7 test is named after the test it mirrors, with `Smtp_`, `Imap_` or `Pop3_` before it;
a data row's case is the method name followed by its row's values, e.g.
`Smtp_Send_ForcedPasswordMechanism_LogsInAndStoresTheMessage(CRAM-MD5, False, ESMTPA)`.

- **Content.** Each client gets its own `surl` over its own fresh `--directory`, on `smtp` alone or
  on `smtp` beside `imap`, `imaps`, `pop3` or `pop3s`, as the mirrored class starts it. The IMAP and
  POP3 cases seed the inbox over `smtp` first, through upstream curl for both runs, because the seed
  is the case's content and not what is measured. A conversation of several client runs (append then
  fetch, `CREATE` then list, `STORE` then `EXPUNGE`, `DELE` then list) compares each run.
- **Request bytes.** Recorded through a fresh relay per client run on every plaintext conversation.
  A conversation that upgrades with `STARTTLS` or `STLS` is not recorded, because after the upgrade
  the bytes are the TLS library's; its plaintext twin compares curl's own bytes. A connection the test
  holds open itself (`--max-connections 1`, a maildrop in use) goes straight to `surl`.
- **Normalisation this family adds** to ADR-0089 decision 4's table, each for a value the clock or
  `surl` chooses afresh per run and neither client decides:
  - the date in the `Received:` trace field, `<date>`, in output and stored mail;
  - the `UIDVALIDITY` value, `<uidvalidity>`, in output (`EXAMINE`, and POP3's `UIDL` unique id);
  - the `CRAM-MD5` digest and the `APOP` digest, keyed by `surl`'s random challenge, and the
    `DIGEST-MD5` server `nonce` the client echoes, in request bytes and asserted standard error lines;
  - the port in `OAUTHBEARER`'s GS2 header (`port=`), which is the run's own listener.
  - `surl`'s note of how a TLS connection ended is left out (ADR-0089 Amendment 1).

## Findings

None. The table lists each Phase 7 finding by test; a test fails when a difference appears that
the table does not list, and when a listed one stops appearing (ADR-0089 decision 5).

| Test | Mirrors | Finding |
| --- | --- | --- |
