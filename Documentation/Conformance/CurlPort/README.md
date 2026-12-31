# Phase 7: the Curl port measured beside pinned upstream curl

Phase 7 runs the Curl port (https://github.com/StewartScottRogers/Curl) through the same conversations
as pinned upstream curl, each client against its own fresh `surl`, and judges every difference by
upstream curl (ADR-0003 decision 6;
[ADR-0089](../../Planning/Decisions/ADR-0089-how-phase-7-measures-the-curl-port-against-surl-beside-pinned-upstream-curl.md)).
A disagreement is the port's defect. It is filed on the port's own board through
[`Port-Board-Handoff.md`](Port-Board-Handoff.md), and Surl does not change to make the port pass.

This file sums up the findings files in this folder. Each family file is the record for its family:
its Phase 7 test reads the file's findings tables, so the file stays true of the code (ADR-0089
decision 5).

## What was measured

Every family was measured again, after the pin moved, at one port commit and one Surl commit (ADR-0089
decision 10; BL-3207). `linux-x64` and `osx-arm64` were then run again with BL-3214's comparison. A family file whose
rows that run did not change still records BL-3207's Surl commit and run 52937723326. Earlier measurements are in this
folder's git history.

- **Curl port:** commit `b2557fd96b629ff7d57a81b5d6ef4a82e68e9a99` (`CurlPortBuilds.json`):
  - `win-x64` `curl.exe` SHA-256 `0231F0AB4D4A0FA7CC12E130453F32AE27A27F488C1C02D587058F314B307726`, whose
    `--version` says `curl 8.23.0 (Windows) libcurl/8.23.0 Schannel`;
  - `win-x64` `Libcurl.dll` SHA-256 `71298CF198DD4313C248BE25A02E45067BBFB23B3AEE1255CAA04F9B560D209D`
    (kind `library`, the libcurl rows only);
  - `linux-x64` `curl` `D760FEE75083846EEA2FD146275F6FD88B6DC40EE82D41590190A38E51D22DE8` and `osx-arm64` `curl`
    `8B661BE405CD930E81048CA80C524F6E2F85EDE627920DE5711791B098BEAAFA` (the run builds the port from the commit;
    the `osx-arm64` hash is not stable between builds).
- **Surl:** commit `1bff763882090e5b6f829950255cc59921ec100c` (`win-x64`) and
  `6449d36b6981ac7cd43bec32e6ec43794464081d` (`linux-x64` and `osx-arm64`, BL-3214).
- **Date:** 2026-12-31. `win-x64` on a developer machine; `linux-x64` and `osx-arm64` in run
  [52951870613](https://github.com/StewartScottRogers/Surl/actions/runs/52951870613) of `curl-port-phase-7`.
- **Upstream curl** (`UpstreamCurlBuilds.json`), each case paired with the build its mirrored test runs
  (ADR-0089 decision 2):
  - the Windows reference build, SHA-256 `0E773709C3A44DB47B88B71351D902027682ED87C3BD3821009E454BACCA8778`
    (curl 8.21.0, Schannel);
  - the static OpenSSL build, SHA-256 `589C8E4D297B4831C82ADF0261FC1CA57CE59D663B91B4106D2EE7DFF3972648`
    (curl 8.21.0, OpenSSL 4.0.1);
  - the reference build's `libcurl-4.dll`, SHA-256 `799F7EEFC3C9DA9C80EC5AEA221A02B3AFE2C5350C6B45FD5A4865E7E2D4E574`;
  - `linux-x64`: the static build `153CA463957609117D21A848BE29B70691B85F9E5CC9370C7DAA037B839A4E45` and the
    OpenLDAP build `4418AD0292EB222B746096021817FE99E646E1506DA034A2607A264C21C39480` (the `OpenLdap_` cases);
  - `osx-arm64`: the reference build `04E0E69BCD3BD814EC093551A0447AC14EDEEA9D395B468A2025DCB3F766EEBF`,
    which lists no `ldap` or `rtsp`.

## Results

A case is one run pair: a test, or one data row of a data-driven test. Each cell is "cases compared /
agreements / listed differences". No case showed a Surl defect.

| Family file | `win-x64` | `linux-x64` | `osx-arm64` |
| --- | --- | --- | --- |
| [HTTP/1.1 and HTTPS](Http.md) | 53 / 49 / 4 | 36 / 36 / 0 | 36 / 36 / 0 |
| [FTP and FTPS](Ftp.md) | 43 / 43 / 0 | 43 / 43 / 0 | 43 / 43 / 0 |
| [SCP and SFTP](Ssh.md) | 77 / 67 / 10 | 74 / 73 / 1 | 74 / 72 / 2 |
| [SMTP, IMAP and POP3](Mail.md) | 121 / 121 / 0 | 121 / 121 / 0 | 121 / 121 / 0 |
| [DICT, Gopher, TELNET, TFTP and MQTT](Dict-Gopher-Telnet-Tftp-Mqtt.md) | 26 / 26 / 0 | 26 / 26 / 0 | 26 / 26 / 0 |
| [WebSocket](WebSocket.md) | 20 / 20 / 0 | 20 / 20 / 0 | 20 / 20 / 0 |
| [LDAP and LDAPS](Ldap.md) | 22 / 19 / 3 | 47 / 46 / 1 | not measurable |
| [SMB and SMBS](Smb.md) | 24 / 24 / 0 | 24 / 24 / 0 | 24 / 4 / 20 |
| [RTSP](Rtsp.md) | 16 / 16 / 0 | 16 / 16 / 0 | not measurable |
| [HTTP/2](Http2.md) | 15 / 15 / 0 | 15 / 15 / 0 | 15 / 15 / 0 |
| [HTTP/3](Http3.md) | 13 / 12 / 1 | 13 / 13 / 0 | 13 / 12 / 1 |
| [libcurl rows](Libcurl.md) | 20 / 19 / 1 | not measurable | not measurable |
| [Upstream test cases](Upstream-Test-Cases.md) (plus not comparable: 25, 16, 21) | 1,208 / 1,189 / 19 | 1,327 / 1,303 / 24 | 1,315 / 1,291 / 24 |
| **All** | **1,658 / 1,620 / 38** | **1,762 / 1,736 / 26** | **1,687 / 1,640 / 47** |

What the listed differences are:

- **SMB** agrees on `win-x64` and `linux-x64` since BL-3214 made the comparison leave out the NTLMv1 responses
  (ADR-0089 Amendment 11). The 20 `osx-arm64` rows are the port naming its operating system otherwise than the
  paired upstream build ([`Smb.md`](Smb.md) finding 1).
- **HTTP/3** on `osx-arm64` is one error line in which upstream curl's exit code varied between runs
  ([`Http3.md`](Http3.md) finding 3).
- The others are port differences, each in its family file.

**The extended clients** ([`Extended.md`](Extended.md)) are measured by the extended track's own `Integration`
tests, not beside upstream curl (ADR-0089 decision 9), and are outside the sums above. At this commit on
`win-x64`, 141 of 145 pass; the four that fail are Azure cases whose `az://127.0.0.1/...` command lines
are stale: the port now reads them as path-style (BL-3215), so they are not a port finding. Of the six recorded port
defects (EXT-1 to EXT-6) only EXT-1's test was run again.

**Not measurable** (ADR-0089 Amendment 9): the `OpenLdap_` cases and the RTSP family on `osx-arm64`
(the reference build lists no `ldap` or `rtsp`); the `WinLdap_` cases, the libcurl rows and the
`[OSCondition(Windows)]` cases off Windows; the extended clients are outside Phase 7. Each family file with such
cases carries the literal line "not measurable on <platform>: <reason>".

## The handoff

[`Port-Board-Handoff.md`](Port-Board-Handoff.md) holds 41 entries as tasks in the port's own task shape. Entries 1 to
29 are filed on the port's board (BL-1658, 2026-11-24), by running the port's `/task-plan` on the handoff in a session
of the port's repository (ADR-0089 decision 7). Entries 30 to 41 are **not yet filed**. No Surl session writes into
the port's repository. The handoff says which earlier entries no longer show at `b2557fd`. SSH-3 (entry 28) is an
accepted difference by the port's side (port BL-5909); upstream curl's verdict on its two cases is unchanged.
