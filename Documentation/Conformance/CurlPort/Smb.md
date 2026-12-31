# Phase 7 findings: SMB and SMBS

What `CurlPortBesideUpstreamCurlOverSmbTests` in `Conformance/Surl.Conformance.CurlPort.UnitTests` found when it
ran every SMB and SMBS conversation of `UpstreamCurlTransfersFilesWithSurlOverSmbTests` through pinned
upstream curl and the pinned Curl port, each against its own fresh `surl` (ADR-0089, BL-587).

## Measured

| What | Pin |
| --- | --- |
| Curl port | commit `b2557fd96b629ff7d57a81b5d6ef4a82e68e9a99`; `win-x64` `curl.exe` SHA-256 `0231F0AB4D4A0FA7CC12E130453F32AE27A27F488C1C02D587058F314B307726` (`CurlPortBuilds.json`); `linux-x64` and `osx-arm64` built from the same commit |
| Upstream curl | the build with SMB that `PinnedUpstreamCurl` picks: on Windows `589C8E4D297B4831C82ADF0261FC1CA57CE59D663B91B4106D2EE7DFF3972648` (curl 8.21.0, OpenSSL 4.0.1; ADR-0030), elsewhere the reference build |
| Surl | `win-x64`: commit `1bff763882090e5b6f829950255cc59921ec100c`; `linux-x64` and `osx-arm64`: commit `6449d36b6981ac7cd43bec32e6ec43794464081d` |
| Date | 2026-12-31; `win-x64` BL-3207 and BL-3214; `linux-x64` and `osx-arm64` in run [52951870613](https://github.com/StewartScottRogers/Surl/actions/runs/52951870613) of `curl-port-phase-7` (BL-3214) |

## Result

At port `74f3f45` the port refused every `smb://` and `smbs://` URL with `Protocol "smb" is disabled`. At `b2557fd`
it speaks SMB, and every case's exit code, standard output and stored file agree with upstream curl on all three
platforms. Its `--version` still lists neither `smb` nor `smbs` under `Protocols:`.

| Platform | Cases compared | Agreements as the test judges | Listed differences | Not executed |
| --- | ---: | ---: | ---: | ---: |
| `win-x64` | 24 | 24 | 0 | 0 |
| `linux-x64` | 24 | 24 | 0 | 0 |
| `osx-arm64` | 24 | 4 | 20 | 0 |

BL-3214 (ADR-0089 Amendment 11) made the comparison leave out the two 24-byte NTLMv1 responses of the SMB
`SESSION_SETUP_ANDX` request, computed from the random challenge each run's `surl` chooses, and how a refused TLS
connection ended. Run again with that change (2026-12-31), all 24 cases agree on `win-x64` and `linux-x64`. On
`osx-arm64` 20 cases still differ, in another part of the same request (finding 1).

## Findings

The test reads the first column of each table (ADR-0089 decision 5): a listed case must still show its difference,
and an unlisted case must agree. A data-driven case is named `Method[data row]`, the data row's values joined by
`, `; each mirrors the test of the same name. A heading that names a platform in parentheses applies on that platform
alone.

### Findings (osx-arm64)

| Phase 7 test | Finding |
| --- | --- |
| `Download_ServedFile_WritesItsBytes[files/hello.txt]` | [1](#1-the-ports-operating-system-name-on-macos-is-another) |
| `Download_ServedFile_WritesItsBytes[files/big.bin]` | [1](#1-the-ports-operating-system-name-on-macos-is-another) |
| `Download_UserWithDomain_LogsInAsTheUser[WORKGROUP/alice:secret]` | [1](#1-the-ports-operating-system-name-on-macos-is-another) |
| `Download_UserWithDomain_LogsInAsTheUser[WORKGROUP\alice:secret]` | [1](#1-the-ports-operating-system-name-on-macos-is-another) |
| `Download_WrongPasswordOrUserNameCase_Exits67[alice:wrong]` | [1](#1-the-ports-operating-system-name-on-macos-is-another) |
| `Download_WrongPasswordOrUserNameCase_Exits67[ALICE:secret]` | [1](#1-the-ports-operating-system-name-on-macos-is-another) |
| `Download_MissingShareOrFileHiddenShareOrDirectory_Exits78[nosuch/hello.txt]` | [1](#1-the-ports-operating-system-name-on-macos-is-another) |
| `Download_MissingShareOrFileHiddenShareOrDirectory_Exits78[.hidden/x.txt]` | [1](#1-the-ports-operating-system-name-on-macos-is-another) |
| `Download_MissingShareOrFileHiddenShareOrDirectory_Exits78[files/missing.txt]` | [1](#1-the-ports-operating-system-name-on-macos-is-another) |
| `Download_MissingShareOrFileHiddenShareOrDirectory_Exits78[files/sub]` | [1](#1-the-ports-operating-system-name-on-macos-is-another) |
| `Download_MissingShareOrFileHiddenShareOrDirectory_Exits78[files/]` | [1](#1-the-ports-operating-system-name-on-macos-is-another) |
| `Download_DotDotPathAsIs_Exits78` | [1](#1-the-ports-operating-system-name-on-macos-is-another) |
| `Upload_UploadsOff_Exits9AndStoresNothing` | [1](#1-the-ports-operating-system-name-on-macos-is-another) |
| `Upload_UploadsOn_StoresTheBytes[up.txt, files/up.txt]` | [1](#1-the-ports-operating-system-name-on-macos-is-another) |
| `Upload_UploadsOn_StoresTheBytes[big.bin, files/big2.bin]` | [1](#1-the-ports-operating-system-name-on-macos-is-another) |
| `Upload_MissingShare_Exits78` | [1](#1-the-ports-operating-system-name-on-macos-is-another) |
| `Upload_PastMaxFilesize_Exits25AndLeavesNoFile` | [1](#1-the-ports-operating-system-name-on-macos-is-another) |
| `Download_NoAccountsOrNtlmV1NotAccepted_Exits67[--auth, ntlmv1]` | [1](#1-the-ports-operating-system-name-on-macos-is-another) |
| `Download_NoAccountsOrNtlmV1NotAccepted_Exits67[-u, alice:secret]` | [1](#1-the-ports-operating-system-name-on-macos-is-another) |
| `Download_AllowAnonymous_LetsAnyLoginIn` | [1](#1-the-ports-operating-system-name-on-macos-is-another) |

### 1. The port's operating system name on macOS is another

- **Platform:** `osx-arm64` only (run 52951870613); `win-x64` and `linux-x64` agree.
- **Difference:** exit code and output agree. The first differing request byte is the length of the
  `SESSION_SETUP_ANDX` message: the port's is 6 bytes longer (`0x9D` against `0x97`; `0x9E` against `0x98` for the
  anonymous case).
- **Why:** that request ends with the operating system name and `curl` (curl 8.21.0, `lib/smb.c`,
  `smb_send_setup()`). Upstream's build names `aarch64-apple-darwin`; the port's source at `b2557fd` names
  `aarch64-apple-darwin25.0.0` (`SmbCurlOperatingSystem.MacOS`), 6 characters more.
- **What this is:** a difference from the paired build in a build-time string. Surl accepts both.
  Until BL-3214 the NTLMv1 responses of the same message hid it behind them.
