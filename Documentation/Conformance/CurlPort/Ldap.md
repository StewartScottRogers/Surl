# Phase 7 findings: LDAP and LDAPS

What `CurlPortBesideUpstreamCurlOverLdapTests` in `Conformance/Surl.Conformance.CurlPort.UnitTests` found when it
ran every LDAP and LDAPS conversation of `UpstreamCurlSearchesSurlOverLdapTests`,
`UpstreamCurlBindsToSurlOverLdapWithKerberosTests` and `UpstreamCurlBindsAndSearchesSurlOverOpenLdapTests`
through pinned upstream curl and the pinned Curl port, each against its own fresh `surl` (ADR-0089, BL-586).

## Measured

| What | Pin |
| --- | --- |
| Curl port | commit `b2557fd96b629ff7d57a81b5d6ef4a82e68e9a99`; `win-x64` `curl.exe` SHA-256 `0231F0AB4D4A0FA7CC12E130453F32AE27A27F488C1C02D587058F314B307726` (`CurlPortBuilds.json`); `linux-x64` built from the same commit |
| Upstream curl, Windows | `0E773709C3A44DB47B88B71351D902027682ED87C3BD3821009E454BACCA8778`, curl 8.21.0, `WinLDAP` (`WinLdap_` cases) |
| Upstream curl, Linux | `4418AD0292EB222B746096021817FE99E646E1506DA034A2607A264C21C39480`, curl 8.21.0, OpenLDAP 2.6.15 (`OpenLdap_` cases) |
| Surl | commit `1bff763882090e5b6f829950255cc59921ec100c` |
| Date | 2026-12-31 (BL-3207); `linux-x64` in run [52937723326](https://github.com/StewartScottRogers/Surl/actions/runs/52937723326) of `curl-port-phase-7` |

## Result

| Platform | Cases compared | Agreements | Differences | Not executed |
| --- | ---: | ---: | ---: | ---: |
| `win-x64` | 22 | 19 | 3 | 47 (`OpenLdap_`, Linux only) |
| `linux-x64` | 47 | 45 | 2 | 22 (`WinLdap_`, Windows only) |

No case showed a Surl defect. Compared with port `74f3f45`, the port now opens `WinLDAP`'s unused connection
(F1, twelve cases), binds with `--ntlm`, `--negotiate` and `--digest` (F2, all but the Kerberos case), and on
Linux binds with SASL as OpenLDAP does (L-1 to L-3, and two of L-4).

not measurable on linux-x64: the `WinLdap_` cases need upstream curl linked against WinLDAP, which exists on Windows only (ADR-0089 Amendment 9).

not measurable on osx-arm64: the `OpenLdap_` cases (the OpenLDAP supplementary build is Linux only, and the osx-arm64 reference build lists no `ldap`) and the `WinLdap_` cases (upstream curl linked against WinLDAP exists on Windows only) (ADR-0089 Amendment 9).

Compared, per ADR-0089 decision 4: exit code, standard output, the standard error line holding the text
the mirrored test pins, `surl`'s `-v` notes (grouped by exchange number), and the bytes each client
sent on every `ldap://` connection. Bytes are not compared for `ldaps://`, nor where the bind seals the
conversation or carries a random challenge.

## Findings

The test reads the first column of each table (ADR-0089 decision 5); a heading that names a platform in
parentheses applies on that platform alone. Each case mirrors the test of the same name.

### Findings (win-x64)

| Phase 7 test | Finding |
| --- | --- |
| `WinLdapKerberos_NegotiateBind_KerberosAccount_Exits0WithTheEntryThroughTheSealedLayer` | [F2](#f2---negotiate-with-a-kerberos-account-exits-38) |
| `WinLdap_Ldaps_Insecure_Exits38ServerDownBecauseWinLdapChecksTheCertificateItself` | [F3](#f3--k-over-ldaps-skips-the-certificate-check-winldap-still-makes) |
| `WinLdap_Search_SslReqd_Exits4ExplicitTlsNotSupported` | [F4](#f4-an-extra-connection-under---ssl-reqd) |

### Findings (linux-x64)

| Phase 7 test | Finding |
| --- | --- |
| `OpenLdap_SaslBind_GssapiWithATicketFromTheTestKdc_Exits0WithTheBaseEntry` | [L-1](#l-1-the-linux-x64-port-exits-67-on-a-gssapi-bind-with-a-ticket) |
| `OpenLdap_StartTls_UntrustedCertificate_Exits64UseSslFailedNamingTheVerifyResult` | [L-4](#l-4-surl-notes-the-end-of-the-refused-starttls-connection-differently) |

### F2: `--negotiate` with a Kerberos account exits 38

- **Command line:** `curl -sS -m 20 --negotiate -u tester@SURL.TEST:surl-test-password "ldap://localhost:<port>/cn=alice,dc=example,dc=com?cn?base"`.
- **Upstream:** exit 0 with `DN: cn=alice,dc=example,dc=com`. **Port:** exit 38, nothing on standard output.
- **Specification:** curl 8.21.0's `lib/ldap.c`, `ldap_win_bind_auth()`, binds through SSPI with the method
  `--negotiate` names. The cause inside the port is not traced.

### F3: `-k` over `ldaps` skips the certificate check WinLDAP still makes

- **Command line:** `curl -sS -m 20 -k -u alice:secret ldaps://127.0.0.1:<port>/dc=example,dc=com`
  against `surl --user alice:secret --self-signed`.
- **Upstream:** exits 38, writes nothing, with `curl: (38) LDAP local: bind via ldap_win_bind Server Down`.
- **Port:** exits 0 and writes `DN: dc=example,dc=com`.
- **Specification:** curl 8.21.0's `lib/ldap.c` turns `ldaps` over to `WinLDAP`'s own TLS
  (`ldap_sslinit()` with `LDAP_OPT_SSL` on), which checks the self-signed certificate against the Windows store
  whatever `-k` says. Upstream is right by ADR-0003 decision 6.

### F4: an extra connection under `--ssl-reqd`

- **Command line:** `curl -sS -m 20 --ssl-reqd -u alice:secret ldap://127.0.0.1:<port>/dc=example,dc=com`.
- **Both:** exit 4.
- **Difference:** the port opens one more connection than upstream and sends nothing on it, so `surl` notes a
  second exchange (`#2 * Exchange 2 opened: ldap ...`). Upstream refuses `--ssl-reqd` before `WinLDAP` would open
  its own connection. New at `b2557fd`, with the port's fix of F1.

### L-1: the linux-x64 port exits 67 on a GSSAPI bind with a ticket

- **Command line:** `curl -sS -m 20 --resolve ldap.surl.test:<port>:127.0.0.1 --login-options AUTH=GSSAPI -u tester@SURL.TEST: ldap://ldap.surl.test:<port>/dc=example,dc=com`.
- **Upstream:** exit 0 with the base entry. **Port:** exit 67, nothing on standard output.
- **Classification:** port defect; the cause inside the port is not traced.

### L-4: `surl` notes the end of the refused StartTLS connection differently

- **Command line:** `curl -sS -m 20 --ssl-reqd -u alice:secret ldap://127.0.0.1:<port>/dc=example,dc=com` with an
  untrusted certificate.
- **Both:** exit 64 naming the verify result.
- **Difference:** `surl` notes `TLS handshake failed: Cannot determine the frame size ...` for upstream and
  `Exchange 1 ended because the protocol server threw IOException: ...` for the port. This is how a refused TLS
  connection ended; it is not a port defect, and ADR-0089 Amendment 11 (BL-3214) leaves it out of the comparison.
  No `linux-x64` run has had that change yet, so the row stays until one shows the case agreeing.
