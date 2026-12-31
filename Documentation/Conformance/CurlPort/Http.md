# Phase 7 findings: HTTP/1.1 and HTTPS

The Curl port measured beside pinned upstream curl against a live `surl` (ADR-0089), by
`Conformance/Surl.Conformance.CurlPort.UnitTests/CurlPortBesideUpstreamCurlOverHttpTests.cs` (BL-580). It mirrors
every test of `UpstreamCurlFetchesFromSurlOverHttp11Tests`, `UpstreamCurlFetchesFromSurlOverHttpsTests`,
`UpstreamCurlLogsInToSurlOverHttpTests`, `UpstreamCurlTrustsSurlsHostCertificateTests` and
`UpstreamCurlLogsInToSurlWithKerberosTests`. Upstream curl is right (ADR-0003 decision 6): each finding
below is a difference of the port's, for the port's own board, and Surl does not change for it.

## What was measured

- **Curl port:** commit `b2557fd96b629ff7d57a81b5d6ef4a82e68e9a99` (`CurlPortBuilds.json`). `win-x64` `curl.exe` SHA-256
  `0231F0AB4D4A0FA7CC12E130453F32AE27A27F488C1C02D587058F314B307726`; `linux-x64` and `osx-arm64` built from the same
  commit by the run below.
- **Surl:** commit `1bff763882090e5b6f829950255cc59921ec100c`.
- **Date and runs:** 2026-12-31 (BL-3207); `win-x64` on a developer machine, `linux-x64` and `osx-arm64` in run
  [52937723326](https://github.com/StewartScottRogers/Surl/actions/runs/52937723326) of `curl-port-phase-7`.
- **Upstream curl, `win-x64`:** the reference build, SHA-256 `0E773709C3A44DB47B88B71351D902027682ED87C3BD3821009E454BACCA8778`
  (curl 8.21.0, Schannel), and for the Negotiate and Ed25519 host-certificate cases, as their mirrored tests run it,
  the static OpenSSL build `589C8E4D297B4831C82ADF0261FC1CA57CE59D663B91B4106D2EE7DFF3972648` (curl 8.21.0, OpenSSL 4.0.1).

## Results

| Platform | Cases compared | Agreements | Differences | Not executed |
| --- | ---: | ---: | ---: | ---: |
| `win-x64` | 53 | 49 | 4 | 4 (mirrored tests run only off Windows) |
| `linux-x64` | 36 | 36 | 0 | 21 |
| `osx-arm64` | 36 | 35 | 1 | 21 |

No case showed a Surl defect. Compared with port `74f3f45`, SASL GSSAPI over SMTP, IMAP and POP3 (finding 3, six
cases) now agrees, the SFTP disconnect order (finding 2) agrees on Windows and Linux, and the port now offers
`ssh-ed25519` (finding 1 is now a key-exchange difference only).

not measurable on linux-x64: the cases under `[OSCondition(OperatingSystems.Windows)]` test Windows-only behaviour (Negotiate through SSPI, Windows-build answers); the other platform's answer is pinned by its own `ConditionMode.Exclude` test where one exists, and that test is in the run (ADR-0089 Amendment 9).

not measurable on osx-arm64: the cases under `[OSCondition(OperatingSystems.Windows)]` test Windows-only behaviour (Negotiate through SSPI, Windows-build answers); the other platform's answer is pinned by its own `ConditionMode.Exclude` test where one exists, and that test is in the run (ADR-0089 Amendment 9).

## Findings

The test reads the first column of each table (ADR-0089 decision 5); a heading that names a platform in
parentheses applies on that platform alone.

### Findings (win-x64)

| Test | Mirrors | Finding |
| --- | --- | --- |
| `Download_Ed25519HostCertificateOnTheOpenSslWindowsBuild_AgreesThePlainKeyAndExits60` | `UpstreamCurlTrustsSurlsHostCertificateTests.Download_Ed25519HostCertificateOnTheOpenSslWindowsBuild_AgreesThePlainKeyAndExits60` | [1](#1-the-port-agrees-another-key-exchange-than-the-openssl-build) |
| `NegotiateOverHttp_Account_ExitsZeroWithTheFilesBytes` | `UpstreamCurlLogsInToSurlOverHttpTests.NegotiateOverHttp_Account_ExitsZeroWithTheFilesBytes` | [4](#4-the-ports-negotiate-does-not-fall-back-to-ntlm) |
| `NegotiateOverHttp_WrongPassword_IsRefusedWithHttpReturnedError` | `UpstreamCurlLogsInToSurlOverHttpTests.NegotiateOverHttp_WrongPassword_IsRefusedWithHttpReturnedError` | [4](#4-the-ports-negotiate-does-not-fall-back-to-ntlm) |
| `Get_ThrowawayCertificate_IsServedOverHttp11ToTheSchannelBuild` | `UpstreamCurlFetchesFromSurlOverHttpsTests.Get_ThrowawayCertificate_IsServedOverHttp11ToTheSchannelBuild` | [5](#5-the-port-speaks-http2-where-the-windows-reference-build-cannot) |

### Findings (osx-arm64)

| Test | Mirrors | Finding |
| --- | --- | --- |
| `Download_RsaHostCertificateWithThePlainKeyPinned_DownloadsTheFile` | `UpstreamCurlTrustsSurlsHostCertificateTests.Download_RsaHostCertificateWithThePlainKeyPinned_DownloadsTheFile` | [2](#2-the-port-closes-the-sftp-channel-before-it-disconnects) |

### 1. The port agrees another key exchange than the OpenSSL build

- **Command line:** `curl -sS --knownhosts <known_hosts> -u tester:secret {surl}/a.txt`, against
  `surl -v --hostkey <Ed25519 key> --hostcert <its certificate> sftp://127.0.0.1:0/`. Paired with the static OpenSSL build.
- **Both:** exit 60 with the same standard error, and `surl` agrees `ssh-ed25519`.
- **First differing surl note (line 4):** upstream `SSH negotiated kex curve25519-sha256, ...`; port
  `SSH negotiated kex diffie-hellman-group-exchange-sha256, ...`.
- **Why:** the port offers the WinCNG backend's lists whatever it runs on, the root of [`Ssh.md`](Ssh.md) SSH-1.
  Against port `74f3f45` this case exited 2 because the port offered no Ed25519 host key; that part is fixed.

### 2. The port closes the SFTP channel before it disconnects

- **Platform:** `osx-arm64` only at this commit (run 52937723326); `win-x64` and `linux-x64` agree.
- **Command line:** `curl -sS --hostpubsha256 <surl's ssh-rsa key SHA-256> -u tester:secret {surl}/a.txt`.
- **Exit code and output:** both 0 with the file's bytes.
- **First differing surl note (line 12):** upstream `SFTP session ended: client EOF`; port
  `SSH disconnect received: 11 Shutdown`. This is the order of the two clients' teardown, which ADR-0089
  Amendment 11 (BL-3214) leaves uncompared in this family too. No `osx-arm64` run has had that change yet, so the
  row stays until one shows the case agreeing.

### 4. The port's Negotiate does not fall back to NTLM

- **Command lines:** `curl -sS --negotiate -u tester:secret {surl}/hello.txt` and
  `curl -sS -f --negotiate -u tester:wrong {surl}/hello.txt`, against
  `surl --auth negotiate --user-file <tester:secret> http://127.0.0.1:0/` on a machine with no Kerberos
  realm for `127.0.0.1`. Paired with the static OpenSSL build, the unpatched 8.21.0 build ADR-0042 pins
  because it still offers NTLM inside SPNEGO.
- **Right password:** both exit 0; upstream writes `hello from surl`, the port writes `401 Unauthorized`.
- **Wrong password:** both exit 22; upstream's stderr is `curl: (22) The requested URL returned error: 401`,
  the port's is `curl: (22) InitializeSecurityContext failed: SEC_E_NO_CREDENTIALS (0x8009030e) - No credentials are available in the security package`.
- **Right behaviour:** RFC 4559 section 4 carries SPNEGO (RFC 4178) tokens in `Negotiate`, and SPNEGO may
  negotiate NTLMSSP when Kerberos is unavailable; curl 8.21.0 as tagged does. The port behaves as the Windows
  reference build does, which carries upstream's later `!ntlm` change (ADR-0040, ADR-0042). The port's maintainer
  decides which upstream behaviour the port follows.

### 5. The port speaks HTTP/2 where the Windows reference build cannot

- **Command line:** `curl -sS -k -w %{http_version} {surl}/hello.txt` against `surl --self-signed https://127.0.0.1:0/`.
- **Upstream:** exit 0, `hello from surl` then `1.1`: the Schannel reference build has no `HTTP2` feature.
- **Port:** exit 0, `hello from surl` then `2`: it now offers `h2` by ALPN, which fixed [`Http2.md`](Http2.md) finding 1.
- **What this is:** a difference from the paired build only. Upstream builds with HTTP/2 offer `h2` here too
  (RFC 9113 section 3.2). The port's maintainer decides whether to record it as intended.
