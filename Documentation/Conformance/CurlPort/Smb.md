# Phase 7 findings: SMB and SMBS

What `CurlPortBesideUpstreamCurlOverSmbTests` in `Conformance/Surl.Conformance.CurlPort.UnitTests` found when it
ran every SMB and SMBS conversation of `UpstreamCurlTransfersFilesWithSurlOverSmbTests` through pinned
upstream curl and the pinned Curl port, each against its own fresh `surl` (ADR-0089, BL-587).

## Measured

| What | Pin |
| --- | --- |
| Curl port | commit `b2557fd96b629ff7d57a81b5d6ef4a82e68e9a99`; `win-x64` `curl.exe` SHA-256 `0231F0AB4D4A0FA7CC12E130453F32AE27A27F488C1C02D587058F314B307726` (`CurlPortBuilds.json`); `linux-x64` and `osx-arm64` built from the same commit |
| Upstream curl | the build with SMB that `PinnedUpstreamCurl` picks: on Windows `589C8E4D297B4831C82ADF0261FC1CA57CE59D663B91B4106D2EE7DFF3972648` (curl 8.21.0, OpenSSL 4.0.1; ADR-0030), elsewhere the reference build |
| Surl | commit `1bff763882090e5b6f829950255cc59921ec100c` |
| Date | 2026-12-31 (BL-3207); `linux-x64` and `osx-arm64` in run [52937723326](https://github.com/StewartScottRogers/Surl/actions/runs/52937723326) of `curl-port-phase-7` |

## Result

At port `74f3f45` the port refused every `smb://` and `smbs://` URL with `Protocol "smb" is disabled`. At `b2557fd`
it speaks SMB, and every case's exit code, standard output and stored file agree with upstream curl on all three
platforms. Its `--version` still lists neither `smb` nor `smbs` under `Protocols:`.

| Platform | Cases compared | Agreements as the test judges | Listed differences | Not executed |
| --- | ---: | ---: | ---: | ---: |
| `win-x64` | 24 | 3 | 21 | 0 |
| `linux-x64` | 24 | 4 | 20 | 0 |
| `osx-arm64` | 24 | 4 | 20 | 0 |

**The listed differences are not shown to be port defects.** They come from two values the comparison does not yet
leave out:

- **20 cases, every platform:** the request bytes differ first at offset 116 of connection 0. That is where the SMB
  `SESSION_SETUP_ANDX` request carries the two 24-byte NTLMv1 responses, which are computed from the random
  challenge each run's `surl` chooses. ADR-0089 decision 4 says such responses are replaced;
  `RequestBytesNormalisation` replaces those of NTLMSSP messages only. With those 48 bytes zeroed in a local,
  uncommitted change on `win-x64` (2026-12-31), all 20 agreed.
- **`Smbs_SelfSignedCertificateNotTrusted_Exits60`, `win-x64` only:** `surl` notes
  `TLS handshake failed: Received an unexpected EOF or 0 bytes from the transport stream.` for the port's connection
  and nothing for upstream's. It is how a refused TLS connection ended, which ADR-0089 Amendment 1 leaves uncompared
  on `https` only.

The rows stay listed because the test fails on an unlisted difference. They are to be removed when the comparison
leaves these two values out.

## Findings

The test reads the first column of each table (ADR-0089 decision 5): a listed case must still show its difference,
and an unlisted case must agree. A data-driven case is named `Method[data row]`, the data row's values joined by
`, `; each mirrors the test of the same name. A heading that names a platform in parentheses applies on that platform
alone.

| Phase 7 test | Finding |
| --- | --- |
| `Download_ServedFile_WritesItsBytes[files/hello.txt]` | NTLMv1 response bytes |
| `Download_ServedFile_WritesItsBytes[files/big.bin]` | NTLMv1 response bytes |
| `Download_UserWithDomain_LogsInAsTheUser[WORKGROUP/alice:secret]` | NTLMv1 response bytes |
| `Download_UserWithDomain_LogsInAsTheUser[WORKGROUP\alice:secret]` | NTLMv1 response bytes |
| `Download_WrongPasswordOrUserNameCase_Exits67[alice:wrong]` | NTLMv1 response bytes |
| `Download_WrongPasswordOrUserNameCase_Exits67[ALICE:secret]` | NTLMv1 response bytes |
| `Download_MissingShareOrFileHiddenShareOrDirectory_Exits78[nosuch/hello.txt]` | NTLMv1 response bytes |
| `Download_MissingShareOrFileHiddenShareOrDirectory_Exits78[.hidden/x.txt]` | NTLMv1 response bytes |
| `Download_MissingShareOrFileHiddenShareOrDirectory_Exits78[files/missing.txt]` | NTLMv1 response bytes |
| `Download_MissingShareOrFileHiddenShareOrDirectory_Exits78[files/sub]` | NTLMv1 response bytes |
| `Download_MissingShareOrFileHiddenShareOrDirectory_Exits78[files/]` | NTLMv1 response bytes |
| `Download_DotDotPathAsIs_Exits78` | NTLMv1 response bytes |
| `Upload_UploadsOff_Exits9AndStoresNothing` | NTLMv1 response bytes |
| `Upload_UploadsOn_StoresTheBytes[up.txt, files/up.txt]` | NTLMv1 response bytes |
| `Upload_UploadsOn_StoresTheBytes[big.bin, files/big2.bin]` | NTLMv1 response bytes |
| `Upload_MissingShare_Exits78` | NTLMv1 response bytes |
| `Upload_PastMaxFilesize_Exits25AndLeavesNoFile` | NTLMv1 response bytes |
| `Download_NoAccountsOrNtlmV1NotAccepted_Exits67[--auth, ntlmv1]` | NTLMv1 response bytes |
| `Download_NoAccountsOrNtlmV1NotAccepted_Exits67[-u, alice:secret]` | NTLMv1 response bytes |
| `Download_AllowAnonymous_LetsAnyLoginIn` | NTLMv1 response bytes |

### Findings (win-x64)

| Phase 7 test | Finding |
| --- | --- |
| `Smbs_SelfSignedCertificateNotTrusted_Exits60` | how the refused TLS connection ended |
