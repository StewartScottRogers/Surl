# Phase 7 findings: SCP and SFTP

What `CurlPortBesideUpstreamCurlOverSshTests` in `Conformance/Surl.Conformance.CurlPort.UnitTests` found when it
ran every SCP and SFTP conversation of `UpstreamCurlTransfersFilesWithSurlOverScpTests`,
`UpstreamCurlTransfersFilesWithSurlOverSftpTests`, `UpstreamCurlLogsInToSurlOverSshTests`,
`UpstreamCurlOffersSshAlgorithmsTests` and `UpstreamCurlAgreesWeakSshAlgorithmsWithSurlTests` through
pinned upstream curl and the pinned Curl port, each against its own fresh `surl` and with its own empty
`HOME` and `USERPROFILE` (ADR-0089, ADR-0051 decision 8, BL-582).

## Measured

| What | Pin |
| --- | --- |
| Curl port | commit `b2557fd96b629ff7d57a81b5d6ef4a82e68e9a99`; `win-x64` `curl.exe` SHA-256 `0231F0AB4D4A0FA7CC12E130453F32AE27A27F488C1C02D587058F314B307726` (`CurlPortBuilds.json`); `linux-x64` and `osx-arm64` built from the same commit |
| Upstream curl, reference | SHA-256 `0E773709C3A44DB47B88B71351D902027682ED87C3BD3821009E454BACCA8778` (curl 8.21.0, Schannel, libssh2 1.11.1 on WinCNG; every Windows case but those below) |
| Upstream curl, OpenSSL | SHA-256 `589C8E4D297B4831C82ADF0261FC1CA57CE59D663B91B4106D2EE7DFF3972648` (curl 8.21.0, OpenSSL 4.0.1; ADR-0063), paired with `KexInit_OpenSslWindowsBuild_ListsTheOpenSslAlgorithms` and every `UpstreamCurlAgreesWeakSshAlgorithmsWithSurlTests` case (ADR-0089 decision 2) |
| Surl | commit `1bff763882090e5b6f829950255cc59921ec100c` |
| Date | 2026-12-31 (BL-3207); `linux-x64` and `osx-arm64` in run [52937723326](https://github.com/StewartScottRogers/Surl/actions/runs/52937723326) of `curl-port-phase-7` |

## Result

| Platform | Cases compared | Agreements | Port differences | Not executed |
| --- | ---: | ---: | ---: | ---: |
| `win-x64` | 77 | 67 | 10 (SSH-1, SSH-4, SSH-5) | 8 |
| `linux-x64` | 74 | 73 | 1 (SSH-5) | 11 |
| `osx-arm64` | 74 | 72 | 2 (SSH-3) | 11 |

No case showed a Surl defect. SSH-2, an `scp` teardown note, was removed earlier and does not return.

Compared, per ADR-0089 decision 4 and its amendments: exit code, standard output, the `curl: (N)`
standard error line, the files `surl` stored for each upload case, and `surl`'s `*` notes with each
run's throwaway host-key fingerprint replaced by `<sha256>` and `<md5>`. No request bytes: the SSH
transport is encrypted. `HostKey_OtherSha256Pinned_Exits60` compares no standard error, since curl's
refusal names that run's own fingerprint; upstream's line is still checked against the mirrored
assertion. The three local-file cases (`-o` with `-C -`, `-R`, and `-Q "mtime …"` with `-R`) give each
run its own output file and compare its bytes and modification time as stored files.

Not compared (ADR-0089's BL-582 amendment): the notes `surl` writes as the client tears the connection
down - `SSH disconnect received`, `SSH channel N ended`, `SFTP session ended`, `Exchange N ended`, and
the SCP download's final acknowledgement note. Their order is the client SSH layer's (the port closes
the channel before it disconnects; libssh2 disconnects alone) and races the client's exit.

The `KEXINIT` cases run each client against its own `ClientKexInitRecorder` rather than `surl`, and
compare the identification line and the ten name-lists it records, beside the exit code and output
(both clients exit 2 when the recorder hangs up).

Intermittent: about one SSH connection in 256 from the reference build fails with exit 2,
`-8, Unable to exchange encryption keys`. That is libssh2 1.11.1 on WinCNG's own defect (ADR-0062), not
Surl's and not the port's; a re-run passes. It showed in several cases across this measurement's runs, so a
case where either run fails exactly that way is measured again, both runs, up to three attempts
(ADR-0089's BL-582 amendment).

## Findings

The test reads the first column of this table (ADR-0089 decision 5): a listed case must still show its
port defect, and an unlisted case must agree. A data-driven case is named `Method[data row]`.

| Phase 7 test | Mirrors | Finding |
| --- | --- | --- |
| `KexInit_OpenSslWindowsBuild_ListsTheOpenSslAlgorithms` | `UpstreamCurlOffersSshAlgorithmsTests.KexInit_OpenSslWindowsBuild_ListsTheOpenSslAlgorithms` | [SSH-1](#ssh-1-the-port-offers-only-the-wincng-backends-ssh-algorithms) |

### Findings (win-x64)

SSH-1 shows on Windows only for its four cases here: the linux-x64 port build agrees with upstream curl on them
(run 44044472038, BL-1343, and again in run 52937723326). SSH-4 shows on Windows alone; SSH-5 also on
`linux-x64`. A heading that names a platform in parentheses applies on that platform alone.

| Phase 7 test | Mirrors | Finding |
| --- | --- | --- |
| `Download_CipherOnlySurlOffers_AgreesItAndWritesTheFile[blowfish-cbc]` | `UpstreamCurlAgreesWeakSshAlgorithmsWithSurlTests.Download_CipherOnlySurlOffers_AgreesItAndWritesTheFile` | [SSH-1](#ssh-1-the-port-offers-only-the-wincng-backends-ssh-algorithms) |
| `Download_CipherOnlySurlOffers_AgreesItAndWritesTheFile[cast128-cbc]` | `UpstreamCurlAgreesWeakSshAlgorithmsWithSurlTests.Download_CipherOnlySurlOffers_AgreesItAndWritesTheFile` | [SSH-1](#ssh-1-the-port-offers-only-the-wincng-backends-ssh-algorithms) |
| `Download_MacOnlySurlOffers_AgreesItAndWritesTheFile[hmac-ripemd160]` | `UpstreamCurlAgreesWeakSshAlgorithmsWithSurlTests.Download_MacOnlySurlOffers_AgreesItAndWritesTheFile` | [SSH-1](#ssh-1-the-port-offers-only-the-wincng-backends-ssh-algorithms) |
| `Download_MacOnlySurlOffers_AgreesItAndWritesTheFile[hmac-ripemd160@openssh.com]` | `UpstreamCurlAgreesWeakSshAlgorithmsWithSurlTests.Download_MacOnlySurlOffers_AgreesItAndWritesTheFile` | [SSH-1](#ssh-1-the-port-offers-only-the-wincng-backends-ssh-algorithms) |
| `HostKey_OnlyEllipticCurveOnTheWindowsBuild_Exits2NoCommonHostKeyAlgorithm[ecdsa-sha2-nistp256]` | `UpstreamCurlLogsInToSurlOverSshTests.HostKey_OnlyEllipticCurveOnTheWindowsBuild_Exits2NoCommonHostKeyAlgorithm` | [SSH-4](#ssh-4-the-port-also-offers-ssh-ed25519-on-windows) |
| `HostKey_OnlyEllipticCurveOnTheWindowsBuild_Exits2NoCommonHostKeyAlgorithm[ssh-ed25519]` | `UpstreamCurlLogsInToSurlOverSshTests.HostKey_OnlyEllipticCurveOnTheWindowsBuild_Exits2NoCommonHostKeyAlgorithm` | [SSH-4](#ssh-4-the-port-also-offers-ssh-ed25519-on-windows) |
| `KexInit_WindowsBuild_ListsTheWinCngAlgorithms` | `UpstreamCurlOffersSshAlgorithmsTests.KexInit_WindowsBuild_ListsTheWinCngAlgorithms` | [SSH-4](#ssh-4-the-port-also-offers-ssh-ed25519-on-windows) |
| `KexInit_CompressedSsh_ListsZlibBeforeNone` | `UpstreamCurlOffersSshAlgorithmsTests.KexInit_CompressedSsh_ListsZlibBeforeNone` | [SSH-4](#ssh-4-the-port-also-offers-ssh-ed25519-on-windows) |
| `HostKey_NoPinAndNoKnownHostsFile_Exits2` | `UpstreamCurlLogsInToSurlOverSshTests.HostKey_NoPinAndNoKnownHostsFile_Exits2` | [SSH-5](#ssh-5-the-port-exits-60-where-curl-8210-exits-2-for-a-missing-known_hosts-file) |

### Findings (linux-x64)

| Phase 7 test | Mirrors | Finding |
| --- | --- | --- |
| `HostKey_NoPinAndNoKnownHostsFile_Exits2` | `UpstreamCurlLogsInToSurlOverSshTests.HostKey_NoPinAndNoKnownHostsFile_Exits2` | [SSH-5](#ssh-5-the-port-exits-60-where-curl-8210-exits-2-for-a-missing-known_hosts-file) |

### Findings (osx-arm64)

| Phase 7 test | Mirrors | Finding |
| --- | --- | --- |
| `Download_CipherOnlySurlOffersOnTheMacOsBuild_AgreesItAndCurlCrashes[blowfish-cbc]` | `UpstreamCurlAgreesWeakSshAlgorithmsWithSurlTests.Download_CipherOnlySurlOffersOnTheMacOsBuild_AgreesItAndCurlCrashes` | [SSH-3](#ssh-3-upstream-curl-crashes-on-the-osx-arm64-build-where-the-port-downloads-the-file) |
| `Download_CipherOnlySurlOffersOnTheMacOsBuild_AgreesItAndCurlCrashes[cast128-cbc]` | `UpstreamCurlAgreesWeakSshAlgorithmsWithSurlTests.Download_CipherOnlySurlOffersOnTheMacOsBuild_AgreesItAndCurlCrashes` | [SSH-3](#ssh-3-upstream-curl-crashes-on-the-osx-arm64-build-where-the-port-downloads-the-file) |

#### SSH-3: upstream curl crashes on the osx-arm64 build where the port downloads the file

- **Cases:** `curl -sS --hostpubsha256 <surl's ssh-rsa SHA-256> -u tester:secret sftp://…/a.txt` against
  `surl --allow-weak-ssh-algorithms` offering only `blowfish-cbc` or only `cast128-cbc`.
- **Upstream:** both runs negotiate `curve25519-sha256`, `rsa-sha2-512`, the offered cipher and `hmac-sha2-256`, then
  upstream exits 139 (a crash) with empty output and no login reaches `surl`. The mirrored test pins that crash
  (`...AgreesItAndCurlCrashes`), so upstream completes the exchange as the test asserts.
- **Port:** negotiates the same algorithms, logs in, reads `/a.txt` (12 bytes) and exits 0 with `hello world`.
- **Classification:** port difference from upstream's measured behaviour, not a Surl defect. Upstream's crash is
  a defect of the macOS libssh2 build with these two legacy ciphers, not behaviour curl documents; the port is
  listed because the comparison cannot call a working download right where upstream crashed. The cause inside the
  port is not traced.
- **Accepted difference:** both cases, `[blowfish-cbc]` and `[cast128-cbc]`, are an accepted difference. The
  port's side decided on 2026-11-24 to keep downloading and not copy the crash; port BL-5909 records that
  decision ([handoff](Port-Board-Handoff.md) entry 28). That is the port's choice about its own behaviour, not
  evidence about Surl (ADR-0003): upstream curl's verdict on these cases is unchanged (exit 139, empty output,
  as pinned upstream curl measured), and both stay listed in the table above, which the Phase 7 test reads.

### SSH-1: the port offers only the WinCNG backend's SSH algorithms

- **Phase 7 tests:** the five rows above. Paired upstream build: the OpenSSL static-curl build
  (`589C8E4D…`), as each mirrored test runs it.
- **Command lines:**
  - `curl -sS -k sftp://127.0.0.1:<port>/x` against a `ClientKexInitRecorder` (the `KEXINIT` case);
  - `curl -sS --hostpubsha256 <surl's ssh-rsa SHA-256> -u tester:secret sftp://127.0.0.1:<port>/a.txt`
    against `surl sftp://… --throwaway-hostkey --user tester:secret --allow-weak-ssh-algorithms`, with
    `--ssh-ciphers blowfish-cbc` or `--ssh-ciphers cast128-cbc` (curl run with `OPENSSL_CONF` activating
    OpenSSL's `legacy` provider), or `--ssh-ciphers aes128-ctr --ssh-macs hmac-ripemd160` or
    `… hmac-ripemd160@openssh.com`.
- **Upstream:** the `KEXINIT` offers, in order, kex
  `curve25519-sha256,curve25519-sha256@libssh.org,ecdh-sha2-nistp256,ecdh-sha2-nistp384,ecdh-sha2-nistp521,`
  then the Diffie-Hellman list; host keys `ecdsa-sha2-nistp256,…,ssh-ed25519,ssh-ed25519-cert-v01@openssh.com,`
  then the RSA list; ciphers adding `aes256-gcm@openssh.com,aes128-gcm@openssh.com`, `blowfish-cbc` and
  `cast128-cbc`; MACs adding `hmac-ripemd160,hmac-ripemd160@openssh.com`. Each weak-algorithm download
  exits 0 with `hello world\n`, and `surl` notes `SSH negotiated … cipher blowfish-cbc/blowfish-cbc …`
  (or the cipher or MAC named).
- **Port:** the `KEXINIT` differs from line 2 (the kex name-list): it offers the Windows
  reference build's WinCNG lists (`diffie-hellman-group-exchange-sha256,…,kex-strict-c-v00@openssh.com`;
  no GCM, Blowfish, CAST-128 or RIPEMD-160; RSA host keys only when measured at `74f3f45`, followed by the
  `ssh-ed25519` names since `b2557fd`, SSH-4). Each weak-algorithm download exits 2,
  `curl: (2) Failure establishing ssh session: -5, Unable to exchange encryption keys`, no output, and
  `surl` notes `SSH no common cipher algorithm; client offered chacha20-poly1305@openssh.com,aes256-ctr,…`
  (or `no common MAC algorithm`).
- **Beside it:** `KexInit_WindowsBuild_ListsTheWinCngAlgorithms` agreed at `74f3f45`; at `b2557fd` it differs
  in the host key name-list alone (SSH-4).
- **What is right:** upstream curl 8.21.0 with libssh2 1.11.1 offers the algorithms of the crypto
  backend libssh2 was built with (libssh2 1.11.1 `src/crypt.c`, `src/mac.c`, `src/kex.c` and
  `src/hostkey.c`, whose OpenSSL entries are compiled in under `LIBSSH2_OPENSSL`); RFC 4253 section 6.3
  names `blowfish-cbc` and `cast128-cbc` as OPTIONAL ciphers, RFC 5656 the ECDH and ECDSA names, RFC
  8731 `curve25519-sha256` and RFC 8709 `ssh-ed25519`. A client that is upstream curl's port on an
  OpenSSL-backed build offers those; the port offers the WinCNG backend's lists whatever it runs on.
  Whether the port should follow the OpenSSL builds or keep the reference build's lists is the port
  maintainer's call; against the OpenSSL pairing these cases use, it differs.

### SSH-4: the port also offers ssh-ed25519 on Windows

- **Measured:** 2026-12-31 on `win-x64` (BL-3205), port commit `b2557fd96b629ff7d57a81b5d6ef4a82e68e9a99`,
  `curl.exe` SHA-256 `0231F0AB4D4A0FA7CC12E130453F32AE27A27F488C1C02D587058F314B307726`, Surl commit
  `09a685afbf4ff9c20197a08857fbf70dcaf2beb4`. Upstream is the reference build `0E773709…8778`.
- **Phase 7 tests:** four of the SSH-4 and SSH-5 rows above: both
  `HostKey_OnlyEllipticCurveOnTheWindowsBuild_…` rows and the two `KEXINIT` cases.
- **Upstream:** the host key name-list is
  `rsa-sha2-512,rsa-sha2-256,rsa-sha2-512-cert-v01@openssh.com,rsa-sha2-256-cert-v01@openssh.com,ssh-rsa,ssh-rsa-cert-v01@openssh.com`.
  Against a `surl` holding only an Ed25519 host key it exits 2,
  `curl: (2) Failure establishing ssh session: -5, Unable to exchange encryption keys`.
- **Port:** the same list followed by `ssh-ed25519,ssh-ed25519-cert-v01@openssh.com`. Against the Ed25519 key it
  negotiates `ssh-ed25519`, logs in and exits 0 with `hello world`. With only an ECDSA key, and in the two
  `KEXINIT` cases, exit codes and output agree and only the offered list differs.
- **Cause:** the port changed this on purpose between `74f3f45` and `b2557fd` (port commit `a0c9623ca9`, port
  BL-6604 and ADR-1589), so that its Windows build reaches an Ed25519-only server.
- **What is right:** upstream curl 8.21.0 on libssh2 1.11.1's WinCNG backend offers RSA host keys only, as
  measured. The port's reason is its own and is no evidence about Surl (ADR-0003).

### SSH-5: the port exits 60 where curl 8.21.0 exits 2 for a missing known_hosts file

- **Measured:** as SSH-4.
- **Phase 7 test:** `HostKey_NoPinAndNoKnownHostsFile_Exits2`.
- **Command line:** `curl -sS -u tester:secret sftp://127.0.0.1:<port>/a.txt`, with an empty `HOME` and
  `USERPROFILE`, against `surl sftp://… --throwaway-hostkey --user tester:secret`.
- **Upstream:** exit 2, `curl: Could not find a known_hosts file` and `curl: (2) Failed initialization`; no
  connection reaches `surl`.
- **Port:** connects, agrees `rsa-sha2-512`, and exits 60,
  `curl: (60) SSL peer certificate or SSH remote key was not OK`.
- **Cause:** between `74f3f45` and `b2557fd` the port moved to curl 8.23.0's behaviour, which connects before
  it looks for `known_hosts` (port commit `4530fdb8c8`, port BL-6267 and ADR-1536).
- **What is right:** the reference release is curl 8.21.0, which exits 2, as measured. This is a difference
  between releases that the port chose, listed here because the comparison is with 8.21.0.

## Not measurable

not measurable on linux-x64: the cases under `[OSCondition(OperatingSystems.Windows)]` test Windows-only behaviour; the other platform's answer is pinned by its own `ConditionMode.Exclude` test where one exists, and that test is in the run (ADR-0089 Amendment 9).

not measurable on osx-arm64: the cases under `[OSCondition(OperatingSystems.Windows)]` test Windows-only behaviour; the other platform's answer is pinned by its own `ConditionMode.Exclude` test where one exists, and that test is in the run (ADR-0089 Amendment 9).
