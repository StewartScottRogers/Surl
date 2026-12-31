# Phase 7 findings: upstream curl's own test cases

What `CurlPortBesideUpstreamCurlOverUpstreamTestCasesTests` in `Conformance/Surl.Conformance.CurlPort.UnitTests`
found when it played every case on the platform's `Documentation/Conformance/upstream-test-cases-passing.<platform>.txt` -
the upstream test cases (tag `curl-8_21_0`) Surl's runner passes with pinned upstream curl as the client
(ADR-0080) - twice: with the paired pinned upstream build and with the pinned Curl port, each run against its own
fresh server halves (ADR-0089 decision 1(b), amendment 7; BL-591). Each case's own `<verify>` section judges both
runs: it was written for upstream curl, so a port run that fails it while upstream's passes is a port finding,
never a Surl change (ADR-0003 decision 6).

## Measured

| What | Pin |
| --- | --- |
| Curl port | commit `b2557fd96b629ff7d57a81b5d6ef4a82e68e9a99` (`CurlPortBuilds.json`); `win-x64` `curl.exe` SHA-256 `0231F0AB4D4A0FA7CC12E130453F32AE27A27F488C1C02D587058F314B307726`, `--version` `curl 8.23.0 (Windows) libcurl/8.23.0 Schannel`; `linux-x64` and `osx-arm64` built from the same commit |
| Upstream curl | the builds ADR-0080's runner pairs with each case (`UpstreamCurlBuilds.json`) |
| Surl | commit `1bff763882090e5b6f829950255cc59921ec100c` |
| Date | 2026-12-31 (BL-3207); `linux-x64` and `osx-arm64` in run [52937723326](https://github.com/StewartScottRogers/Surl/actions/runs/52937723326) of `curl-port-phase-7` |

## Result

Upstream passed every case compared, so no case showed a Surl defect.

| Platform | Cases | Upstream passed | Port passed | Port defects | Not comparable |
| --- | ---: | ---: | ---: | ---: | ---: |
| `win-x64` | 1,233 | 1,233 | 1,189 | 19 | 25 |
| `linux-x64` | 1,343 | 1,343 | 1,303 | 24 | 16 |
| `osx-arm64` | 1,336 | 1,336 | 1,291 | 24 | 21 |

On `win-x64` by family (a case's family is its first `<server>`'s):

| Family | Cases | Port passed | Port defects | Not comparable |
| --- | ---: | ---: | ---: | ---: |
| dict | 1 | 1 | 0 | 0 |
| ftp | 191 | 190 | 1 | 0 |
| gopher | 5 | 5 | 0 | 0 |
| http | 776 | 744 | 13 | 19 |
| http-proxy | 2 | 2 | 0 | 0 |
| httptls+srp | 4 | 0 | 0 | 4 |
| mail (imap, pop3, smtp) | 163 | 158 | 5 | 0 |
| mqtt | 16 | 16 | 0 | 0 |
| smb | 2 | 0 | 0 | 2 |
| socks | 5 | 5 | 0 | 0 |
| ssh (scp, sftp) | 52 | 52 | 0 | 0 |
| telnet | 1 | 1 | 0 | 0 |
| tftp | 15 | 15 | 0 | 0 |

**Not comparable:** runtests would skip the case for the port's build (it lacks the protocol or feature the case
asks for, such as `TLS-SRP`, `h2c`, `ECH`, `ssl-sessions`, `OpenSSL` or `!Schannel`; on `win-x64`, tests 1451 and
1850 want `smb`, which the port's `Protocols:` line does not list).

Cases upstream skips for want of a Debug build or a libtests binary are not compared (`ToleratedSkipReasons`).
Nothing of decision 4's normalisation applies: the case's `<verify>` section, with upstream's own strip lines, is
the comparison, applied identically to both runs.

## Findings

The test reads the first column of each table (ADR-0089 decision 5): a listed case must still show its port defect,
and an unlisted case upstream passes must pass with the port too. A heading that names a platform in parentheses
applies on that platform alone.

| Case | Family | Port's first failing section | Finding |
| --- | --- | --- | --- |
| `test33` | http | `protocol` | [UTC-6](#utc-6-a-resumed-put-sends-nothing) |
| `test251` | ftp | timeout | [UTC-4](#utc-4-active-mode-ftp-with-p-and-a-slow-server-does-not-finish) |
| `test319` | http | `data` | [UTC-7](#utc-7---raw-writes-one-newline-more) |
| `test426` | http | `errorcode` | [UTC-8](#utc-8---data-with---continue-at-exits-43) |
| `test750` | http | `stderr` | [UTC-9](#utc-9-a-bad-connect-answer-exits-8) |
| `test798` | http | `file` (`log/jar798.txt`) | [UTC-1](#utc-1-a-cookie-with-a-domain-attribute-equal-to-the-host-is-saved-as-host-only) |
| `test838` | mail | timeout | [UTC-2](#utc-2-an-empty-sasl-external-response-is-sent-as-an-empty-line-not-) |
| `test884` | mail | `protocol` | [UTC-2](#utc-2-an-empty-sasl-external-response-is-sent-as-an-empty-line-not-) |
| `test943` | mail | `protocol` | [UTC-2](#utc-2-an-empty-sasl-external-response-is-sent-as-an-empty-line-not-) |
| `test1041` | http | `protocol` | [UTC-6](#utc-6-a-resumed-put-sends-nothing) |
| `test1136` | http | `file` (`log/jar1136.txt`) | [UTC-1](#utc-1-a-cookie-with-a-domain-attribute-equal-to-the-host-is-saved-as-host-only) |
| `test1402` | http | `file` (`log/test1402.c`) | [UTC-3](#utc-3---libcurl-writes-its-options-in-another-order) |
| `test1404` | http | `file` (`log/test1404.c`) | [UTC-3](#utc-3---libcurl-writes-its-options-in-another-order) |
| `test1405` | ftp | `file` (`log/test1405.c`) | [UTC-3](#utc-3---libcurl-writes-its-options-in-another-order) |
| `test1406` | mail | `file` (`log/test1406.c`) | [UTC-3](#utc-3---libcurl-writes-its-options-in-another-order) |
| `test1407` | mail | `file` (`log/test1407.c`) | [UTC-3](#utc-3---libcurl-writes-its-options-in-another-order) |
| `test1465` | http | `file` (`log/test1465.c`) | [UTC-3](#utc-3---libcurl-writes-its-options-in-another-order) |
| `test1683` | http | `errorcode` | [UTC-10](#utc-10---no-clobber-goes-past-100-files) |

### Findings (win-x64)

| Case | Family | Port's first failing section | Finding |
| --- | --- | --- | --- |
| `test2500` | http | `stdout` | [UTC-11](#utc-11-two-http3-cases-write-no-response) |
| `test2503` | http | `stdout` | [UTC-11](#utc-11-two-http3-cases-write-no-response) |

### Findings (linux-x64)

| Case | Family | Port's first failing section | Finding |
| --- | --- | --- | --- |
| `test1001` | http | `protocol` | [UTC-6](#utc-6-a-resumed-put-sends-nothing) |
| `test1002` | http | `protocol` | [UTC-6](#utc-6-a-resumed-put-sends-nothing) |
| `test1072` | http | `errorcode` | [UTC-5](#utc-5-the-port-exits-65-where-upstream-exits-25-on-a-chunked-put-to-an-http10-server) |
| `test1073` | http | `errorcode` | [UTC-5](#utc-5-the-port-exits-65-where-upstream-exits-25-on-a-chunked-put-to-an-http10-server) |
| `test2058` | http | `protocol` | [UTC-6](#utc-6-a-resumed-put-sends-nothing) |
| `test2059` | http | `protocol` | [UTC-6](#utc-6-a-resumed-put-sends-nothing) |
| `test2060` | http | `protocol` | [UTC-6](#utc-6-a-resumed-put-sends-nothing) |

### Findings (osx-arm64)

| Case | Family | Port's first failing section | Finding |
| --- | --- | --- | --- |
| `test1001` | http | `protocol` | [UTC-6](#utc-6-a-resumed-put-sends-nothing) |
| `test1002` | http | `protocol` | [UTC-6](#utc-6-a-resumed-put-sends-nothing) |
| `test1072` | http | `errorcode` | [UTC-5](#utc-5-the-port-exits-65-where-upstream-exits-25-on-a-chunked-put-to-an-http10-server) |
| `test1073` | http | `errorcode` | [UTC-5](#utc-5-the-port-exits-65-where-upstream-exits-25-on-a-chunked-put-to-an-http10-server) |
| `test2058` | http | `protocol` | [UTC-6](#utc-6-a-resumed-put-sends-nothing) |
| `test2059` | http | `protocol` | [UTC-6](#utc-6-a-resumed-put-sends-nothing) |
| `test2060` | http | `protocol` | [UTC-6](#utc-6-a-resumed-put-sends-nothing) |

Each case is run as runtests runs it (`UpstreamTestCaseCommandLine`): `-q`, `--output log/curl<N>.out`,
`--include`, `--trace-ascii log/trace<N>` and `--trace-time` as the case asks, then the case's `<command>`.
Upstream's result is "the case passed": exit code, output, protocol bytes and files all as `<verify>` says.
Upstream is right by ADR-0003 decision 6; the causes inside the port are not traced.

### UTC-1: a cookie with a domain attribute equal to the host is saved as host-only

- **Cases:** test798 "HTTP cookies in a folded header" and test1136 "Check cookies against PSL".
- **Upstream:** the jar's line is `#HttpOnly_.localhost	TRUE	/p4	TRUE	0	flavor	tasty` (test798) and
  `.z-1.compute-1.amazonaws.com	TRUE	/	FALSE	0	test5	forbidden5` (test1136): a leading dot and `TRUE`.
- **Port:** no leading dot and `FALSE`.
- **What is right:** RFC 6265 section 5.3 step 6: a cookie whose `Domain` attribute domain-matches the host is a
  domain cookie, even when it equals the host. Upstream's `lib/cookie.c` at 8.21.0 does so.

### UTC-2: an empty SASL EXTERNAL response is sent as an empty line, not `=`

- **Cases:** test838 (IMAP), test884 (POP3) and test943 (SMTP), "external authentication without credentials".
- **Upstream:** after the server's empty challenge, sends the line `=` and exits 0.
- **Port:** sends an empty line (POP3 and SMTP: `<protocol>` line 3 is `\r\n` where `=\r\n` is expected); over IMAP
  it does not finish within the case's 60-second limit.
- **What is right:** RFC 4422 section 4 and the profiles (RFC 4954, 5034, 4959) let a client send an empty initial
  response as `=`; upstream's `lib/curl_sasl.c` does.

### UTC-3: `--libcurl` writes its options in another order

- **Cases:** test1402, 1404, 1405, 1406, 1407 and 1465.
- **Upstream:** writes the `curl_easy_setopt` calls in the order the case's `<file>` gives.
- **Port:** writes the same calls in another order; the transfer itself agrees.
- **What is right:** the generated program is upstream's documented output of `--libcurl`, and the cases pin its text.

### UTC-4: active-mode FTP with `-P` and a slow server does not finish

- **Case:** test251 "FTP dir list, PORT with specified IP and slow response".
- **Upstream:** exits 0 with the case's commands. **Port:** at times stopped after the case's 60-second limit.
- **Timing:** a timing-dependent finding (ADR-0089 amendment 10): judged either way. It finished on all three
  platforms in the 2026-12-31 measurement.

### UTC-5: the port exits 65 where upstream exits 25 on a chunked PUT to an HTTP/1.0 server

- **Cases:** test1072 and test1073 (`linux-x64` and `osx-arm64`; both pass on Windows).
- **Upstream:** exit 25 (upload failed). **Port:** exit 65.

### UTC-6: a resumed PUT sends nothing

- **Cases:** test33 "HTTP PUT with resume" (`-T <file> -C 50`), test1041 "HTTP PUT with resume from end of
  already-uploaded file" (`-C -`), and on `linux-x64` and `osx-arm64` test1001, 1002, 2058, 2059 and 2060 (`--digest`
  with `-T <file> -C 2 -X GET` through a proxy).
- **Upstream:** sends the request with `Content-Range` as the case's `<protocol>` pins it.
- **Port:** the server half records no request head; the port's connection, where there is one, closes with no bytes.

### UTC-7: `--raw` writes one newline more

- **Case:** test319 "HTTP GET gobbledigook transfer-encoded data in raw mode".
- **Upstream:** writes the response bytes as received. **Port:** the output differs at line 3 by one added `\n`.

### UTC-8: `--data` with `--continue-at` exits 43

- **Case:** test426 (`-d foobar -C 3`).
- **Upstream:** exit 2 (the two options together are refused). **Port:** exit 43.

### UTC-9: a bad CONNECT answer exits 8

- **Case:** test750 "HTTP CONNECT with proxy returning HTML and closing".
- **Upstream:** `curl: (43) Invalid response header`. **Port:** `curl: (8) Invalid response header`.

### UTC-10: `--no-clobber` goes past 100 files

- **Case:** test1683 "HTTP GET without clobber when 100 files already exist".
- **Upstream:** exit 23. **Port:** exit 0.

### UTC-11: two HTTP/3 cases write no response

- **Cases:** test2500 "HTTP/3 GET" (`--http3`) and test2503 "HTTP/3 header-api" (`--http3-only` with
  `-w '%{header_json}\n'`), `win-x64`.
- **Upstream:** writes the `HTTP/3 200` response the case's `<stdout>` pins.
- **Port:** test2500 writes nothing; test2503 writes only the `-w` JSON. Both cases pass with the port on
  `linux-x64` and `osx-arm64`.
