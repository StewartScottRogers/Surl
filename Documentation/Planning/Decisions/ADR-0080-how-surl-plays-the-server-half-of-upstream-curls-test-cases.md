# ADR-0080 — How Surl plays the server half of upstream curl's test cases

- **Status:** Accepted
- **Date:** 2026-11-04
- **Decided by:** Claude under Stewart's delegation (root `CLAUDE.md`, "Decisions"), 2026-11-04,
  in BL-386 (FR-053, success criterion 2).
- **Amended:** 2026-11-04 in BL-390, decision 4 (the strip subset as the corpus writes it).
- **Amended:** 2026-11-05 by [ADR-0123](ADR-0123-what-plays-the-server-half-of-upstream-dns-test-cases.md), decision 2 (the `dns` row).
- **Amended:** 2026-11-11 in BL-858, decision 2 (the `telnet` server half echoes and closes, for test 1452).
- **Amended:** 2026-11-12 by [ADR-0152](ADR-0152-when-the-http-test-case-half-closes-after-an-empty-reply-part.md), decision 2 (the HTTP half's connection rule).
- **Amended:** 2026-11-14 in BL-1129, BL-858's amendment of decision 2 (a final line feed is not echoed).
- **Amended:** 2026-11-14 by [ADR-0154](ADR-0154-how-the-http-2-and-http-3-server-halves-play-upstreams-nghttpx-gateway.md), decision 2 (the `http/2` and `http/3` row).
- **Amended:** 2026-11-14 by [ADR-0155](ADR-0155-what-the-mqtt-test-case-half-sends-for-the-seven-mqttd-server-commands.md), decision 2 (the MQTT half's `<servercmd>` words).
- **Amended:** 2026-11-14 by [ADR-0156](ADR-0156-what-the-ftp-test-case-half-sends-for-nodataconn425-nodataconn421-nodataconn150-pasvbadip-and-retrweirdo.md), decision 2 (five more FTP `<servercmd>` words).
- **Amended:** 2026-11-26 in BL-1808, decisions 2, 3, 5 and 6 (where port variables and SSH keys
  are made, and the Debug build and `libtests` binary of
  [ADR-0173](ADR-0173-a-debug-upstream-curl-8-21-0-build-from-source-for-the-http-2-and-http-3-test-cases-that-need-one.md)
  and [ADR-0174](ADR-0174-how-upstream-libtest-programs-are-built-pinned-and-run-by-the-conformance-runner.md)).
- **Amended:** 2026-11-27 in BL-1835, decisions 2 and 3 (the server halves decision 2's table marks
  "not built" are built).
- **Amended:** 2026-11-27 in BL-1856, decision 2 (the certificate the `https` half serves, and no
  `rtsp` server half).
- **Amended:** 2026-12-03 in BL-2340, decision 3 (which `<precheck>` and `<postcheck>` lines are
  played in C#; decided, built by BL-2341 and BL-2342).
- **Amended:** 2026-12-03 in BL-2341, that amendment's section 6 (the listing pattern gains the `.`
  `test613.pl` has after its fourth group, which BL-2340 had left out).
- **Amended:** 2026-12-10 in BL-2593, the BL-2340 amendment's Consequences (case 614's chmod is answered OK
  since ADR-0054 Amendment 3).
- **Amended:** 2026-12-31 in BL-3183, test 1286's sorted-list `<strippart>` line is applied.
- **Amended:** 2026-12-31 in BL-3186 and BL-3204, the HTTP half's `upgrade` and the RTSP half's `rtp:`.
- **Amends:** nothing. [ADR-0003](ADR-0003-upstream-curl-is-surls-only-oracle.md) (only pinned
  builds run, never the Curl port), [ADR-0002](ADR-0002-mirror-the-curl-ports-project-map.md)
  decision 3 (`Surl.Conformance` references Abstractions only; protocol servers never reference each
  other), [ADR-0010](ADR-0010-the-server-side-tls-contract.md) (the TLS contract, client certificates
  included) and [ADR-0026](ADR-0026-rtsp-conformance-on-macos-where-the-pinned-build-has-no-rtsp.md)
  (macOS's reference build has no `rtsp`) are applied as written. No contract in
  `Surl.Protocol.Abstractions` changes.

## Context

Success criterion 2 of the [product overview](../../Product/Product-Overview.md): "Surl plays the
server half of upstream curl's test cases, with a pinned upstream build as the client, and each
case's verify section passes. The pass rate is stated per release and only rises." Its
"Constraints" add that upstream test data copied in keeps curl's notice beside it, and that Surl is
written from specifications, curl's documentation and measurement, not by translating upstream's
test servers. BL-387 to BL-397 build what this ADR decides.

**The corpus, measured** (tag `curl-8_21_0`, commit `68720b4837284335b2d63cb358f8f6ce65f5bc55`,
checked out with `git` on 2026-11-04 and counted with PowerShell): `tests/data` holds 2,041 files,
2,498,651 bytes - 2,013 test cases (`test<N>`), `DISABLED`, `Makefile.am`, `.gitignore` and 25
data files that cases name (`data1400.c`, `data1705-1.md`, `data320.html` and the like). The
format is `docs/tests/FILEFORMAT.md` at the tag (823 lines, read 2026-11-04). Classifying each case
by the first rule below that applies to it:

| Class | Cases |
| --- | --- |
| Listed in `tests/data/DISABLED` | 19 |
| A unit test (`<tool>` `unit...`, or `<features>` `unittest`) | 82 |
| A libtest program (`<tool>` `lib%TESTNUMBER`, `lib<N>`, `tool%TESTNUMBER`) | 352 |
| Needs a debug build (`<features>` `Debug` or `TrackMemory`) | 50 |
| `<command type="perl">` (no case uses `type="shell"`) | 27 |
| Has a `<precheck>` | 19 |
| Has a `<postcheck>` | 14 |
| Names no server, or only `file` | 87 |
| Names a server Surl has not built (`http-proxy` 24, `socks5` 17, `https-proxy` 5, `socks4` 5, `httptls+srp` 4, `http/2` 4, `dns` 3, `socks5unix` 3, `http/3` 2, `http-unix` 2) | 67 |
| **Left: runnable against the servers Surl has today, before features** | **1,296** |

The 1,296 by first server: `http` 771, `ftp` 191, `smtp` 81, `imap` 60, `pop3` 47, `https` 34,
`sftp` 24, `mqtt` 20, `tftp` 16, `scp` 14, `http-ipv6` 9, `ftps` 8, `ftp-ipv6` 6, `gopher` 3,
`https-mtls` 2, `smb` 2, and one each of `dict`, `telnet`, `gophers`, `gopher-ipv6`, `imaps`,
`pop3s`, `smtps` and `mqtts`. Each pinned build's features then remove more (decision 3).

`<strippart>` and `<stripfile>` hold 322 Perl lines across the corpus: 194 `s` substitutions (190
delimited by `/`, 4 by `:`, flag `g` the only flag), 99 `$_ = '' if /regex/` lines, 4
`$_ = '' if(...)` lines combining `$_ =~ /regex/` and `$_ !~ /regex/` with `and` and `||`, one
`if(s/...//) { ... map ... sort split ... }` (test 1286's Digest field sort) and comments. 56 of
the 1,296 runnable cases use `<strippart>`.

**What a `<reply>` is.** Upstream's test servers do not compute replies; they send the case's
canned bytes. For HTTP and RTSP, `<data>` is the whole response, status line and headers included,
sent verbatim, `<dataNUM>` chosen by the request path's number and by the request's authorisation
scheme (Digest adds 1000, NTLM type 1 adds 1001, type 3 adds 1002, Basic over 1000 adds 1,
Negotiate counts up), `swsbounce` moving to the next part, `<connect>` answering `CONNECT`.
For FTP, `<data>` is the transfer's payload (a listing only after `CWD test-<N>`), `<size>` and
`<mdtm>` answer `SIZE` and `MDTM`, and the command replies are the server's own unless a
`<servercmd>` `REPLY` replaces them. Most of what a case verifies (`<protocol>`, `<stdout>`,
`<errorcode>`) is therefore about the client: an upstream test case tests curl, with a server
following a script. Surl cannot be judged on bytes the script decides, so the question is which
bytes Surl decides.

**How runtests changes each command** (`tests/runner.pm` at the tag): `-q` first unless
`option="no-q"` (line 975), `--output` into the log directory unless the case verifies stdout or
says `no-output` (lines 829 to 832), `--include` unless `no-include` (line 868), and
`--trace-ascii` into the log directory (line 877).

**Certificates.** `tests/certs` at the tag holds no certificate: it holds `.prm` descriptions
(`test-ca.prm`, `test-localhost.prm`, `test-client-cert.prm` and others), `test-ca.cnf` and
`genserv.pl`, which runtests runs (Perl and `openssl`) to generate keys and certificates. 41
references to `%CERTDIR/certs/...` name the generated files (`test-ca.crt` 25 times).

## Decision

### 1. Where the data lives, how it is fetched, its notice and its bytes

- **Where:** `Conformance/Surl.Conformance.UnitTests/UpstreamTestCases/`:
  - `data/` - every file of `tests/data` at the tag but `.gitignore` (it would change what git
    ignores in Surl's tree) and `Makefile.am` (upstream's build glue): the 2,013 cases, `DISABLED`
    and the 25 data files, byte for byte, under their own names;
  - `certs/` - the `.prm` files and `test-ca.cnf` of `tests/certs`, which decision 2's certificate
    generation reads;
  - `COPYING` - upstream curl's `COPYING` from the same commit, verbatim: the notice the files
    carry;
  - `README.md` - the tag, the full commit, the import date, what was left out and why, and how to
    re-import;
  - `SHA256SUMS` - one line per imported file, its SHA-256 and path, written by the importer.
  The test project copies the folder into its output (`CopyToOutputDirectory`), so the tests read
  it beside the test assembly on every platform. It is test data of the test project, not a
  resource of `Surl.Conformance.UnitLibrary`: the library parses whatever cases it is given.
- **How it is fetched:** `Conformance/Surl.Conformance.UnitTests/UpstreamTestCases/Import-UpstreamTestCases.ps1`
  clones `https://github.com/curl/curl` at tag `curl-8_21_0` with `git` (depth 1, sparse:
  `tests/data`, `tests/certs`, `COPYING`) and `-c core.autocrlf=false -c core.eol=lf`, so the
  checkout is the committed bytes; refuses to copy unless `git rev-parse HEAD` is
  `68720b4837284335b2d63cb358f8f6ce65f5bc55`; then replaces the folder's contents and rewrites
  `SHA256SUMS`. It uses no curl at all, so ADR-0003's pinning does not arise: this is source text,
  not a build. Importing another tag is a new ADR, as pinning another build is.
- **Line endings:** `.gitattributes` gains
  `Conformance/Surl.Conformance.UnitTests/UpstreamTestCases/data/** -text` and the same for `certs/**`, so git
  never converts them (FILEFORMAT's `crlf=` attributes, `%CR` and the binary bytes some cases carry
  need the exact bytes). A fast test in `Surl.Conformance.UnitTests` hashes every imported file
  and compares it with `SHA256SUMS`, so a normalisation anywhere - git, an editor, `dotnet format`
  - fails on every platform.
- **Licence:** curl's licence is MIT-style and asks that its notice be kept with copies; `COPYING`
  beside the data is that. Surl's `LICENSE.txt` does not change.

### 2. What "Surl plays the server half" means, server by server, and where the code lives

**The meaning.** The server half of a case is **Surl's own protocol server for the case's
scheme**, on loopback, its real code reading every byte curl sends - request heads and bodies,
commands, packets, TLS handshakes - and keeping or closing connections as it does for any client.
The case's `<reply>` supplies only what FILEFORMAT says the upstream server takes from the case
rather than decides itself, and Surl sends it the way FILEFORMAT documents for that protocol:

- **Verbatim-reply protocols** (`http`, `http-ipv6`, `https`, `https-mtls`, `rtsp`, `rtsp-ipv6`):
  the case's part is the whole response, so Surl writes it unchanged after reading the request with
  its real reader. What the pass rate measures here is Surl's request reading, body framing
  (`Content-Length`, chunked, `Expect: 100-continue`), connection persistence and TLS - not its
  response generation, which success criterion 1's corpus (`Surl.Conformance.UnitTests`'
  `UpstreamCurl...Tests`) already measures.
- **Payload protocols** (`ftp`, `ftp-ipv6`, `ftps`, `imap`, `imaps`, `pop3`, `pop3s`, `smtp`,
  `smtps`, `dict`, `gopher`, `gopher-ipv6`, `gophers`, `telnet`, `mqtt`, `mqtts`, `tftp`): the
  case's part is the content of a transfer - a file, a listing, a message, a definition, a
  published payload - and Surl's server sends it through its own protocol code with its own replies.
  `<size>`, `<mdtm>` and the `<servercmd>` instructions FILEFORMAT lists for these servers
  (`REPLY`, `REPLYLF`, `COUNT`, `DELAY`, `CAPA`, `AUTH`, `RETRNOSIZE`, `RETRSIZE`, `RETRWEIRDO`,
  `PASVBADIP`, `NOSAVE`, `SLOWDOWN`, `SLOWDOWNDATA`, `STOR`, TFTP's `writedelay`) change the named
  reply or timing only. Logins succeed for any user and password unless a `<servercmd>` refuses
  them, through a test-only accept-all authentication policy composed by the test project - a case
  tests curl's login, not Surl's accounts, which ADR-0032's tests prove.
- **File-system protocols** (`scp`, `sftp`, `smb`): no `<reply>`; Surl's server serves the case's
  directory (`%PWD`, `%SFTP_PWD`, the files `<file>` creates) with its own code. `Surl.Conformance`
  generates the SSH client and host keys a case's `%LOGDIR/server/...` paths name and computes
  `%SSHSRVMD5` and `%SSHSRVSHA256` from Surl's host key.

Where a server's own reply differs from the one the upstream test server chose, and the case pins
that byte, the case fails; decision 5 says what triage may do with it. Each `<servercmd>`,
`<postcmd>` or reply attribute a server half does not implement is a named skip
(`servercmd-unsupported:<command>`), never a silent pass.

**Server by server** (FILEFORMAT's 32 names, plus `dns`, `http/3`, `imaps`, `pop3s`, `smtps` and
`mqtts`, which cases name although the list does not):

| `<server>` | Server half | Mode |
| --- | --- | --- |
| `http`, `http-ipv6` | `Surl.Protocol.Http` on `127.0.0.1` or `[::1]` | verbatim reply |
| `https` | `Surl.Protocol.Http` over Surl's TLS with the generated `test-localhost` certificate | verbatim reply |
| `https-mtls` | as `https`, requiring a client certificate issued by the generated `test-ca` (ADR-0010) | verbatim reply |
| `rtsp`, `rtsp-ipv6` | `Surl.Protocol.Rtsp`, `rtp:` server commands included | verbatim reply |
| `ftp`, `ftp-ipv6`, `ftps` | `Surl.Protocol.Ftp`; `ftps` is implicit TLS, as upstream's stunnel-wrapped server | payload |
| `imap`, `pop3`, `smtp` and their `s` forms | `Surl.Protocol.Imap`, `Surl.Protocol.Pop3`, `Surl.Protocol.Smtp`; SMTP records the message for `<upload>` | payload |
| `dict`, `gopher`, `gopher-ipv6`, `gophers`, `telnet`, `mqtt`, `mqtts`, `tftp` | their `Surl.Protocol.<Name>` server | payload |
| `scp`, `sftp`, `smb` | `Surl.Protocol.Ssh`, `Surl.Protocol.Smb` | file system |
| `http/2`, `http/3` | Phase 6's HTTP/2 and HTTP/3 servers, once built | verbatim reply |
| `http-proxy`, `https-proxy`, `socks4`, `socks5`, `socks5unix` | the proxies the overview's "Also in scope" names; not built | `server-not-built` |
| `http-unix` | HTTP over a Unix domain socket listener; not built | `server-not-built` |
| `httptls+srp`, `httptls+srp-ipv6` | TLS-SRP, which `SslStream` cannot offer, so hand-built; not built | `server-not-built` |
| `dns` | the test DNS server `<dns>` sections talk to; not built | `server-not-built` |
| `file`, or no server | curl reads the file system; there is no server half | `no-server-half` |

One table in `Surl.Conformance.UnitLibrary` maps each name to its port variable and whether its
server half exists, so building a server is one row's change. BL-399 plans the four unbuilt rows'
servers; this ADR does not decide them.

**Where the code lives.**

- **`Surl.Conformance.UnitLibrary`** (Abstractions only, ADR-0002): parsing a case into an
  `UpstreamTestCase` (planning name) with FILEFORMAT's preprocessing (`%b64[]`, `%hex[]`,
  `%repeat[]`, `%include`, `%if`/`%else`/`%endif`, `crlf=`, `nonewline=`) and variable
  substitution; the server-name table; selection with skip reasons (decision 3); building the
  command line as runtests does; generating the test certificates from the `.prm` files with the
  BCL's `CertificateRequest`, and the SSH keys; the verify checker with the strip interpreter
  (decision 4); the result lines and the pass-rate file's reading (decision 5). It hands a case's
  reply to a server half as BCL types only - its parts by name as bytes and its `<servercmd>`
  lines as strings - so it needs no protocol library.
- **Each protocol library** gains the optional seam that lets its server take a case's reply
  (planning name `<Protocol>UpstreamTestCaseReplies`), interpreting FILEFORMAT's rules for its
  own protocol - `<dataNUM>` selection and `swsclose` in `Surl.Protocol.Http`, `REPLY` in
  `Surl.Protocol.Ftp` - and recording the bytes it received in arrival order for `<protocol>` and
  `<upload>`. The protocol knows how to read its own requests, so the rules for answering them
  belong beside that code, held to the same quality gates. Shared line-protocol instructions go in
  `Surl.LineProtocol` (BL-395's `touches` already names it). No protocol library references another
  or `Surl.Conformance`.
- **`Surl.Conformance.UnitTests`** composes each server half as `Surl.Console` composes a server
  - the protocol library's server on `Surl.Networking`'s loopback listener - with the seam and the
  accept-all policy injected, and runs the pinned build. **`Surl.Console` never composes the seam:**
  the shipped `surl` has no replay mode and no option for one, and native AOT trims the unused code.

**Amended 2026-11-11 in BL-858** (decided by Claude under Stewart's delegation): upstream test
1452 (`telnet://... --upload-file -`, stdin `test1452`, stdout `test1452` with no newline). BL-396's
Windows run measured it `fail timeout` after 60 s against Surl's own `TelnetProtocolServer`
(ADR-0025), which sends a banner, echoes each line with CRLF and closes only after `quit`, while
upstream's test server negotiates, echoes what it read with no line ending and closes. Decision: **the
server half plays the case; it is not a `test-server-choice` exclusion.** A banner's wording is free,
but a session that ends is what the case verifies about curl (curl uploads stdin, then waits for the
server's close), so the failure is a missing server half, not an arbitrary upstream byte.

- The seam is `TelnetUpstreamTestCaseReplies`, in `Surl.Protocol.Telnet.UnitLibrary`, as decision 2's
  "each protocol library" paragraph says. When injected it puts the server in **echo-and-close mode**:
  no banner, the option negotiation as before, every data byte the client sends echoed verbatim (no
  line ending added, no `quit` needed), and the connection closed once the client has sent its
  input and gone quiet for the case's idle period, or half-closes. It records the bytes received in
  arrival order for `<protocol>`.
- The mode exists only in the test project's composition. `Surl.Console` never composes it, so the
  shipped `surl` keeps ADR-0025's banner, CRLF echo and `quit`.
- Until it lands the case stays a failure (a Surl gap, not an exclusion); no row is added to
  `Upstream-Test-Case-Exclusions.md`. The build is the task filed for this amendment.

### 3. Which cases are out of scope, each class with its skip reason

A case is skipped with the first reason that applies, in this order; each reason is a fixed
string in the result lines and the pass-rate file, and a skip is never counted as a pass:

| Reason | Applies when | Why it is out |
| --- | --- | --- |
| `disabled-upstream` | the case is listed in `data/DISABLED` | upstream does not run it either |
| `unittest` | `<tool>` names a `unit` program, or `<features>` has `unittest` | it tests libcurl's internals with no server |
| `libtest` | `<tool>` names any other program | it needs a program built against libcurl's test hooks; the pinned builds are the `curl` tool (two libraries pinned for one driver each, ADR-0071 decision 10, are not libtest) |
| `debug-build` | `<features>` has `Debug` or `TrackMemory` | the pinned builds are release builds, as is every build curl's users run |
| `perl-command` | `<command type="perl">` (and `type="shell"`, which no case uses at the tag) | no Perl and no shell scripts run (root `CLAUDE.md`, BCL only) |
| `needs-perl` | the command or a file names `%PERL`, a `.pl` script or `%SRCDIR/..` outside the imported data | same, and the imported data is `tests/data` and `tests/certs` only |
| `precheck` | the case has a `<precheck>` | a precheck is a program or Perl script outside the imported data |
| `postcheck` | the case has a `<postcheck>` | same |
| `no-server-half` | no `<server>`, or only `file` | there is nothing for Surl to answer |
| `server-not-built:<name>` | a named server's row says not built | it counts again the day the row flips |
| `protocol-missing:<scheme>` | the scheme is not in the pinned build's `protocols` line | the build cannot speak it (macOS and `rtsp`, ADR-0026) |
| `feature-missing:<name>` | a required feature is absent, or a `!feature` present | runtests skips it too |
| `servercmd-unsupported:<command>` | decision 2's server half does not implement a server command or reply attribute the case uses | not a silent pass |
| `strippart-unsupported` | a strip line falls outside decision 4's subset | not a silent pass |
| `test-server-choice` | decision 5's exclusion list names the case | the verified byte is the upstream test server's arbitrary choice |

**Features.** Only each platform's **reference** build runs the suite: the pass rate is the
reference release's, and a supplementary build (ADR-0017) never stands in for it. A pin's
features are its `features` line, its `protocols` line (each scheme a feature, as runtests makes
them), its TLS backend from its `version` line (`OpenSSL`, `Schannel`), `win32` on Windows, and
the build-option features runtests reads from a debug build's `curlinfo` (`proxy`, `cookies`,
`Mime`, `digest`, `crypto`, `form-api`, `headers-api`, `verbose-strings`, `--libcurl`, `manual`,
`aws`, `ipfs`, `local-http`, `codeset-utf8` and the like): `Surl.Conformance` holds one table of
those a default release build of 8.21.0 enables, and BL-389 measures each against each reference
pin with a probe command before relying on it, recording the probes in its Notes. `Debug`,
`TrackMemory` and `unittest` are never present.

### 4. `<strip>`, `<strippart>` and `<stripfile>` without Perl

`Surl.Conformance` interprets the subset of Perl the corpus uses, with .NET's `Regex` over
Latin-1-decoded lines (so every byte is one character and `\d`, `\w` and `\s` match only ASCII),
`RegexOptions.CultureInvariant`:

- `<strip>`: each line is a regular expression; a protocol line matching it is removed.
- `s<d>pattern<d>replacement<d>flags`, any delimiter `<d>`, flags `g` and `i` (anything else is
  unsupported); the replacement is a Perl double-quoted string with `$1` to `$9` and `${n}` for
  groups and `\r`, `\n`, `\t`, `\\` and `\<d>` for escapes, anything else unsupported.
- `$_ = '' if <condition>;` (removes the line), where a condition is `/regex/` (matched against the
  line), `$_ =~ /regex/`, `$_ !~ /regex/`, parentheses, `and`, `or`, `&&`, `||` and `not`/`!`.
- Blank lines and lines starting with `#` are ignored.

A line outside the subset - test 1286's `map`/`sort`/`split` is the one at the tag - makes the case
skip `strippart-unsupported`, naming the line. Translating such a line into C# for one case is not
done: the subset grows only when a new form appears in several cases, by amending this decision.

**Amended 2026-11-04 in BL-390** (decided by Claude under Stewart's delegation), from reading every
strip line at the tag (104 distinct lines in 262 cases, `UpstreamTestCaseCorpusTests`) and
`singletest_check` in `tests/runtests.pl`:

- `\d`, `\w`, `\s` and their negations are rewritten as ASCII classes, because .NET's match
  Unicode classes that Latin-1 letters such as `é` belong to; a negated one inside brackets
  (`[\S]`) is unsupported. A pattern .NET cannot compile is unsupported.
- An `s///` may end `or $_ = ''` (the line goes when nothing was replaced) and
  either form may end with `;`. Bracket delimiters (`s{...}{...}`) are unsupported, since
  Perl pairs them.
- In a replacement, a backslash before any punctuation stands for that character (`EPRT \|1\|` at
  the tag), as Perl's double-quoted strings make it; a backslash before a letter or digit other than
  `r`, `n`, `t` is unsupported, as are `$` not starting a group and `@` before a name.
- Where runtests keeps only lines Perl counts as true after `<stripfile>` (stdout, stderr, files),
  a line left `0` goes as well as an empty one.
- `or` and `||` bind loosest, then `and` and `&&`, then the negations; Perl ranks the word forms
  lower, which differs only when the forms are mixed without parentheses, as no line at the tag does.
- A blank `<strip>` line is skipped; a `<strip>` line starting with `#` is a regular expression, as
  runtests reads it.

Test 1286's line stays the only one outside the subset.

### 5. The pass rate: where it lives, per platform and per release, and the guard

- **Per-run results.** Each run writes `upstream-test-case-results.<platform>.txt` (`<platform>`
  is the pin's: `win-x64`, `linux-x64`, `osx-arm64`) to the test results directory, one line per
  case in test-number order: `test<N> pass`, `test<N> fail <first differing section>` or
  `test<N> skip <reason>`. CI uploads it as an artifact.
- **The stated rate.** `Documentation/Conformance/Upstream-Test-Case-Pass-Rate.md` holds:
  - a **current** table, one row per platform: the commit, the reference pin's SHA-256, total
    (2,013), runnable, passed, failed, skipped by reason, and `test-server-choice` exclusions
    counted on their own so they cannot hide among the skips; the pass rate is passed over
    runnable;
  - a **releases** table, one row per release and platform, added in the commit that is tagged;
  - beside it, `Documentation/Conformance/upstream-test-cases-passing.<platform>.txt`, the
    numbers of the cases that pass, one per line - the list the guard reads.
  A platform not yet run says "not run" rather than a number (Windows today: the reference build
  is missing on Stewart's machine since 2026-10-05).
- **How a release states it.** Before Stewart tags `v<version>`, the release commit adds the
  releases rows for that version. `.github/workflows/release.yml` copies them into the draft
  release's notes and fails when the file has no row for the tag's version.
- **The guard ("only rises").**
  - The suite's integration test fails when a case listed in its platform's passing list does not
    pass, naming each such case and its first differing section. A case that passes but is not
    listed is written to the test output with the line to add, so the list rises by a copy; it does
    not fail the run.
  - A fast test in `Surl.Conformance.UnitTests` checks that the current table's passed counts equal
    the passing lists' line counts, and that each platform's passed count never falls from one
    releases row to the next.
  - Removing a number from a passing list is how a regression would be hidden, so it is allowed
    only together with a `test-server-choice` entry for that case.
- **`test-server-choice` exclusions.** A failing case whose verified byte the upstream test server
  chose arbitrarily - not the protocol's specification, not what curl needs (a banner's wording, a
  fixed `MDTM` time) - may be listed in `Documentation/Conformance/Upstream-Test-Case-Exclusions.md`,
  one row per case naming the byte, upstream's choice, Surl's answer and why a correct server need
  not send upstream's. Anything else that fails is a Surl defect until measurement shows otherwise
  (success criterion 1) and becomes a task.

### 6. Where the suite runs

- **CI, Linux and macOS.** A job `Upstream test cases` in `.github/workflows/ci.yml`, a matrix of
  `ubuntu-latest` and `macos-latest` with each leg's reference build fetched and verified as the
  conformance step does today, runs the suite's tests (`TestCategory` `Integration` and
  `UpstreamTestCases`); the existing conformance step excludes `UpstreamTestCases`, so its time is
  unchanged. Being part of `CI`, a red suite blocks the dark factory's merge to `master`, which is
  what "only rises" needs.
- **Time budget.** 20 minutes per leg for the suite, inside a 30-minute job timeout. Cases run in
  parallel, each with its own server halves on ephemeral ports and its own `%LOGDIR`, up to the
  processor count; each case is ended after its `<command timeout=>` or 60 seconds and recorded
  `fail timeout`. When a leg outgrows 20 minutes, the job shards by server name across matrix
  entries; that is a task, not a new ADR.
- **Windows.** CI's Windows leg has no pinned build (the runner's Git for Windows is not the pinned
  file), so the Windows row comes from a local run where the reference build is installed, its date
  in the row.
- **Lanes.** A lane runs the fast tests only, as today. A task that works on the suite runs its
  own server's cases locally (`--filter` on the suite's class and a server name) and leaves the
  full run to CI.

## Alternatives considered

- **A replay engine in `Surl.Conformance`** that sends each case's bytes without Surl's servers.
  Rejected: the pass rate would measure the engine, and every case would pass the day it was
  written. The criterion is about Surl.
- **Surl's servers answering with their own responses, the case's reply only as content.** For
  HTTP and RTSP every `<stdout>` carries the case's status line and headers (`Server:`, `Date:`),
  so none of the 814 runnable HTTP cases could pass, and the rate would say nothing. Kept for the
  payload protocols, where FILEFORMAT itself makes the reply content.
- **A `surl` option that loads a case** (a scripted-reply mode in the shipped executable).
  Rejected: it puts a test harness into the product and onto its command line, with `--aihelp`
  facts and an attack surface, for no user of curl; the test project composes the seam instead.
- **One new library holding every server half**, referencing the protocol libraries. Rejected: the
  rules for answering a protocol's requests need that protocol's internals, which would have to be
  made public for it, and the planned tasks' `touches` already put each in its protocol library.
- **Running upstream's own Perl and Python servers or runtests.** Rejected: no Perl or Python runs
  here, and the point is to test Surl.
- **Fetching the data at test time instead of committing it.** Rejected: tests would need the
  network and a moving source; committed bytes with `SHA256SUMS` are reproducible offline.
- **Translating the one complex `<strippart>` (test 1286) into C#.** Rejected: a per-case shim is
  a second oracle; the case skips with its reason.

## Consequences

- BL-387 imports the data and writes the importer, `SHA256SUMS`, the `.gitattributes` lines and
  the hash test; BL-388 parses; BL-389 selects, with decision 3's reasons and the feature probes;
  BL-390 checks verify sections with decision 4's interpreter; BL-391, BL-394 to BL-397 build the
  server halves of decision 2 in each protocol library; BL-392 runs them and adds the CI job of
  decision 6; BL-393 writes decision 5's files, guard and `release.yml` step.
- `Surl.Conformance.UnitLibrary/CLAUDE.md` names what the library holds; the glossary defines
  "upstream test case", "server half", "pass rate" and "skip reason"; FR-053 states the
  requirement.
- BL-399 plans the servers no task builds yet: the HTTP and HTTPS proxies, SOCKS4 and SOCKS5
  (and over a Unix socket), HTTP over a Unix socket, TLS-SRP and the test DNS server - 67 cases at
  the tag wait on them, besides `http/2` and `http/3`, which Phase 6's tasks build.
- The pass rate starts with empty passing lists and rises as each server half lands; nothing
  blocks a merge until a case is first listed.

**Amended 2026-11-14 in BL-1129** (decided by Claude under Stewart's delegation): composing the seam
(`UpstreamTestCaseServerHalves`, idle period 5 s) first measured test 1452 as `fail stdout: expected
"test1452", got "test1452\n"`: curl sends the stdin line with its line feed (`74657374313435320A`)
and a verbatim echo returned it, while the case's stdout is `nonewline`. Decision: echo-and-close
mode echoes every byte verbatim **except a line feed with nothing after it** - a line feed is held
until more data follows, so the final one is never sent. The shipped `surl` is unchanged. After the
change a Windows run writes `test1452 pass` and every case on the Windows passing list still passes.

## Amendment (2026-11-26, BL-1808): where port variables and SSH keys are made, and the Debug build

Decided by Claude under Stewart's delegation. It records what the code does where the decisions
above say otherwise; no behaviour changes.

1. **Port variables** (replaces decision 2's "One table ... maps each name to its port variable and
   whether its server half exists"). `UpstreamTestCaseServers`, in
   `Surl.Conformance.UnitLibrary`, gives each server name's scheme and whether its server half is
   built. Only its `http-proxy`, `https-proxy`, `socks4`, `socks5`, `httptls+srp`,
   `httptls+srp-ipv6` and `dns` rows carry a port variable (`http-unix` and `socks5unix` carry a
   socket path variable). `Surl.Conformance.UnitTests` names the others:
   `UpstreamTestCasesAgainstSurlTests`' `RunEnvironment` gives each composed server half's port
   variable the port that half bound. The library's `UpstreamTestCaseVariables` lists every
   variable name. So building a server can take more than one row's change: the run also lists
   the name in its `ServerFamilies` and, where the row carries no port variable, names it.
2. **SSH keys** (replaces decision 2's "`Surl.Conformance` generates the SSH client and host keys"
   and "and the SSH keys" under "Where the code lives"). `UpstreamTestCaseFileServers`, in
   `Surl.Conformance.UnitTests`, makes them, beside the SSH server half, which needs
   `Surl.Protocol.Ssh`, a library `Surl.Conformance.UnitLibrary` does not reference. One run shares
   one RSA 2048-bit host key, held in memory, from which it computes `%SSHSRVMD5` and
   `%SSHSRVSHA256` (`%SSHKEYALGO` is `ssh-rsa`), and one RSA client key pair, which the run writes
   to each `scp` and `sftp` case's `%LOGDIR/server/curl_client_key` and `.pub`, the only
   `%LOGDIR/server/` paths the imported cases name. The library generates only the test
   certificates.
3. **The Debug build and the `libtests` binary** (amends decisions 3, 5 and 6, as
   [ADR-0173](ADR-0173-a-debug-upstream-curl-8-21-0-build-from-source-for-the-http-2-and-http-3-test-cases-that-need-one.md),
   its amendment 1, and
   [ADR-0174](ADR-0174-how-upstream-libtest-programs-are-built-pinned-and-run-by-the-conformance-runner.md)
   decided them; both are pinned for `linux-x64` only):
   - `Debug` and `TrackMemory` are features of a pin whose `features` line lists `Debug`
     ([ADR-0245](ADR-0245-every-debug-case-runs-with-the-debug-build-where-one-is-pinned.md), amendment 1); `unittest`
     is never one. A case listing either skips `debug-build` when the build it is selected for
     lacks it.
   - The reference build is not the only client. An `smb` case runs with a supplementary build where
     the reference build has no `smb` (`win-x64`,
     [ADR-0030](ADR-0030-static-curl-8-21-0-windows-build-as-a-supplementary-build-for-smb.md));
     cases 358, 359, 2400, 2401, 2406 and 2501 run with the Debug build; and the libtest cases
     2402, 2404, 2407 and 2502 run their program from the pinned `libtests` binary, selected under
     the Debug build's features. Every other libtest case still skips `libtest`, and an admitted
     one skips `libtest-not-built:<program>` when the Debug build is present and the pinned binary
     is not.
   - The guard does not count a listed case skipped `debug-build` in a run with no Debug build, or
     `libtest` or `libtest-not-built` in a run with no `libtests` binary, as a regression.
   - CI's Linux leg of `Upstream test cases` obtains the Debug build and the `libtests` binary
     besides the reference build.

## Amendment (2026-11-27, BL-1835): the server halves decision 2 marks "not built" are built

Decided by Claude under Stewart's delegation. It records what the code does where the decisions
above say otherwise; no behaviour changes.

Every name in the rows decision 2's table marks "not built" now says built in
`UpstreamTestCaseServers`, as do `http/2` and `http/3` (the row worded "once built"), and
`UpstreamTestCasesAgainstSurlTests` composes a server half for each:

| `<server>` | Server half the run composes | Built by |
| --- | --- | --- |
| `http-proxy`, `https-proxy` | `HttpProxyUpstreamTestCaseServer` (`Surl.Protocol.HttpProxy`), in plaintext and behind TLS | BL-556 |
| `socks4`, `socks5`, `socks5unix` | `SocksUpstreamTestCaseServer` (`Surl.Protocol.Socks`); `socks5unix` through a Unix domain socket listener | BL-562 |
| `http-unix` | `HttpUpstreamTestCaseServer` (`Surl.Protocol.Http`) on a Unix domain socket listener | BL-549 |
| `httptls+srp`, `httptls+srp-ipv6` | `UpstreamTestCaseTlsSrpServerHalf`, in `Surl.Conformance.UnitTests`: HTTP over `Surl.TlsSrp` on its own sockets, not behind the serving engine, answering upstream's `gnutls-serv --http` page | BL-568 |
| `dns` | `DnsUpstreamTestCaseServer` (`Surl.Extended.Protocol.DnsQuery`) on a datagram listener ([ADR-0123](ADR-0123-what-plays-the-server-half-of-upstream-dns-test-cases.md)) | BL-570 |
| `http/2`, `http/3` | `Http2GatewayUpstreamTestCaseServer` and `Http3GatewayUpstreamTestCaseServer` (`Surl.Protocol.Http`), as [ADR-0154](ADR-0154-how-the-http-2-and-http-3-server-halves-play-upstreams-nghttpx-gateway.md) decided | BL-1118, BL-1119 |

So no row of the table gives decision 3's `server-not-built:<name>` any more; the selector still
gives it for a server name the table does not hold. The count of cases naming an unbuilt server
under "Context", and what "Consequences" says waits on BL-399, are as of 2026-11-04. A case naming
a built server can still skip for another of decision 3's reasons.

A row saying built does not by itself mean the run composes a server half: the `rtsp` and
`rtsp-ipv6` rows say built, but the run composes none for them. Every case naming an `rtsp` server
at the tag is a libtest program.

## Amendment (2026-11-27, BL-1856): the certificate the `https` half serves, and no `rtsp` server half

Decided by Claude under Stewart's delegation. It records what the code does where the decisions
above say otherwise; no behaviour changes.

1. **Certificates** (replaces decision 2's `https` row's "with the generated `test-localhost`
   certificate"). The `https` half serves the certificate the case's `https` `<server>` line names
   (`https test-localhost0h.pem`, read by `UpstreamTestCaseCertificateName.Find`; BL-1130), and the
   generated `test-localhost` when the case names none. Every other TLS listener of the case's
   `UpstreamTestCaseServerHalves`, and the TLS on its data connections, serves that same
   certificate, except two: the `https-mtls` half serves `test-localhost` and requires a client
   certificate issued by `test-ca` (BL-1131), and the HTTP/3 gateway serves `test-localhost`. So
   `%HTTP2TLSPORT` serves a certificate the case's `https` line names, if it has one; this amends the
   `%HTTP2TLSPORT` row of
   [ADR-0154](ADR-0154-how-the-http-2-and-http-3-server-halves-play-upstreams-nghttpx-gateway.md)
   decision 4. The `httptls+srp` halves serve no certificate.
2. **`rtsp` and `rtsp-ipv6`** (replaces decision 2's `rtsp` row, and `rtsp` and `rtsp-ipv6` in its
   "Verbatim-reply protocols" list). The run composes no `rtsp` server half:
   `Surl.Protocol.Rtsp` has no seam that takes a case's reply, and no server half implements the
   `rtp:` server command. The nine cases naming one at the tag (567 to 572, 577, 689 and 3100) are
   libtest programs, none of them among the libtest cases
   [ADR-0174](ADR-0174-how-upstream-libtest-programs-are-built-pinned-and-run-by-the-conformance-runner.md)
   admits, so each skips `libtest`. A case naming `rtsp` that the selector let through would be
   written `skip server-half-not-composed:rtsp`.

## Amendment (2026-12-03, BL-2340): playing `<precheck>` and `<postcheck>` without Perl

Decided by Claude under Stewart's delegation (root `CLAUDE.md`, "Decisions"), 2026-12-03, in
BL-2340. It amends decision 3's `precheck` and `postcheck` rows. **It decides; nothing in it is
built when it is written:** the selector still skips every case with a `<precheck>` or a
`<postcheck>`. BL-2341 builds the structure and forms 7 to 9, BL-2342 forms 1 to 6.

### Read at the tag

Upstream curl's source at tag `curl-8_21_0` (commit
`68720b4837284335b2d63cb358f8f6ce65f5bc55`), read 2026-12-03; nothing from it was run.

| What | Where |
| --- | --- |
| Only the first line of `<precheck>` runs; output on stdout skips the case with its first line, CR and LF removed, as the reason; no output and a non-zero exit skips it as `precheck command error` | [`tests/runner.pm`](https://github.com/curl/curl/blob/curl-8_21_0/tests/runner.pm) 693-729; the skip is counted by `tests/runtests.pl` 2061 and 1214-1230 |
| The precheck runs before the case's `<file>` files are created | `tests/runner.pm` 1227, then 1248 and 759-798 |
| The lines of `<verify><postcheck>` are joined and run after curl; a non-zero exit fails the case and nothing else is verified; a `<client><postcheck>` stops runtests | `tests/runner.pm` 1144-1167 and 1268-1278; [`tests/runtests.pl`](https://github.com/curl/curl/blob/curl-8_21_0/tests/runtests.pl) 2092-2101, with `singletest_check` only at 2130 |
| `%LT` and `%GT` are `<` and `>` | `tests/testutil.pm` 127-128 |
| `%CLIENTIP` is `127.0.0.1`, `%CLIENT6IP` `[::1]`, `%RESOLVE` the test server program `resolve` | `tests/servers.pm` 131-132 and 3186-3187 |
| `resolve --ipv6 <host>` opens an `AF_INET6` datagram socket, then calls `getaddrinfo` for `AF_INET6`; when either fails it prints `Resolving IPv6 '<host>' did not work` and exits 1 | [`tests/server/resolve.c`](https://github.com/curl/curl/blob/curl-8_21_0/tests/server/resolve.c) 53-62, 86-110 and 125-128 |
| `test610.pl` | [`tests/libtest/test610.pl`](https://github.com/curl/curl/blob/curl-8_21_0/tests/libtest/test610.pl) 28-58 |
| `test613.pl` | [`tests/libtest/test613.pl`](https://github.com/curl/curl/blob/curl-8_21_0/tests/libtest/test613.pl) 36-162 |

### 1. Recognised lines, never run

No Perl, shell or `resolve` program runs. As decision 4 interprets a subset of strip lines,
`Surl.Conformance` recognises the nine line forms below and performs each as a C# action. The
actions of `test610.pl` and `test613.pl` are reimplemented as named C# actions.

- **Where recognition happens.** On the case as the selector parses it: preprocessed, so `%LT` and
  `%GT` already read `<` and `>`, with `%PERL`, `%SRCDIR`, `%RESOLVE`, `%PWD`, `%LOGDIR`,
  `%TESTNUMBER`, `%HOSTIP`, `%CLIENTIP` and `%CLIENT6IP` not given and so still written. The
  patterns therefore name the variables, and a captured path or address is substituted with the
  run's variables (`UpstreamTestCaseVariables.Substitute`) only when the action runs.
- **A whole part, a whole line.** The part must hold exactly one line, and the whole line (without
  its newline) must match one pattern. Anything else is unrecognised: a second line, a leading
  blank, other quoting, another expression.
- **Where each may stand.** A form is recognised only in the section the table gives:
  `<client><precheck>` or `<verify><postcheck>`. A `<client><postcheck>` is never recognised.
- **`PATH`** in the patterns is
  `(?:%PWD/)?%LOGDIR(?:/(?!\.\.?(?:[/ "]|$))(?:%TESTNUMBER|[A-Za-z0-9._-])+)+`: a path inside the
  case's log directory, with no `.` or `..` segment. A relative one is resolved against the case's
  folder, curl's working directory. No action touches anything outside it.
- Patterns are .NET regular expressions with `RegexOptions.CultureInvariant`, anchored with `^` and
  `\z`.

| # | Section | Pattern (between `^` and `\z`) | C# meaning | Cases |
| ---: | --- | --- | --- | --- |
| 1 | precheck | `%PERL -e 'if\("%HOSTIP" !~ /\\\.0\\\.0\\\.1\$/\) \{print "(?<message>[^"'\\$@]*)"; exit\(1\)\}'` | passes when `%HOSTIP` ends `.0.0.1`; otherwise the output is `message` | 8 |
| 2 | precheck | `%PERL -e "print '(?<message>[^'"\\$@]*)' if\('%CLIENTIP' ne '(?<address>[0-9.]+)'\);"` | passes when `%CLIENTIP` is `address`; otherwise the output is `message` | 1082 |
| 3 | precheck | `%RESOLVE --ipv6 ip6-localhost` | the resolve of section 3 | 241 |
| 4 | precheck | `%PERL -e "if\('%CLIENT6IP' ne '(?<address>\[[0-9a-f:]+\])'\) \{print '(?<message>[^'"\\$@]*)';\} else \{exec '%RESOLVE --ipv6 ip6-localhost'; print 'Cannot run precheck resolve';\}"` | when `%CLIENT6IP` is not `address` the output is `message`; otherwise the resolve of section 3 | 1083 |
| 5 | postcheck | `%PERL -e 'exit\(\(stat\("(?<path>PATH)"\)\)\[9\] != (?<seconds>-?[0-9]+)\)'` | passes when `path` exists and its last-write time, in whole Unix seconds rounded down (`DateTimeOffset.ToUnixTimeSeconds`), is `seconds`, which may be negative; a missing path fails | 762 (`-922349651`), 1443 (`960898200`), 1444 (`1234567890`) |
| 6a | precheck | `%PERL -e 'for my \$i \(\(1\.\.100\)\) \{ my \$filename = "(?<prefix>PATH)\.\$i"; open\(FH, ">", \$filename\) or die \$!; print FH "(?<text>[^"'\\$@%]*)" ; close\(FH\) \}'` | writes `prefix.1` to `prefix.100`, each holding exactly the bytes of `text`, no newline | 1683 |
| 6b | postcheck | `%PERL -e 'for my \$i \(\(1\.\.100\)\) \{ my \$filename = "(?<prefix>PATH)\.\$i"; open\(FH, "<", \$filename\) or die \$!; \(<FH> eq "(?<text>[^"'\\$@%]*)" and <FH> eq ""\) or die "incorrect \$filename" ; close\(FH\) \}'` | passes when each of `prefix.1` to `prefix.100` exists and its whole content is exactly `text` | 1683 |
| 7 | either | `%PERL %SRCDIR/libtest/SCRIPT(?: (?:(?:mkdir\|rmdir\|rm\|gone) PATH\|move PATH PATH))+` where `SCRIPT` is `test610.pl`, or `test%TESTNUMBER.pl` in case 610 | the actions of section 4, in order | 608, 610, 611, 612, 624, 625, 627, 638, 639 |
| 8 | precheck | `%PERL %SRCDIR/libtest/SCRIPT prepare (?<directory>PATH)` where `SCRIPT` is `test613.pl`, or `test%TESTNUMBER.pl` in case 613 | `prepare` of section 5 | 613, 614, 615, 1446, 1583 (and 1445) |
| 9 | postcheck | `%PERL %SRCDIR/libtest/SCRIPT postprocess (?<directory>PATH)(?: (?<file>PATH)(?: (?<seconds>-?[0-9]+))?)?`, `SCRIPT` as in form 8 | `postprocess` of section 6 | 613, 614, 615, 1446 (and 1445) |

Form 6a's and 6b's lines are, as preprocessing leaves case 1683's `%GT`, `%LT` and `%LTFH%GT`:

```
%PERL -e 'for my $i ((1..100)) { my $filename = "%LOGDIR/exist%TESTNUMBER.$i"; open(FH, ">", $filename) or die $!; print FH "to stay the same" ; close(FH) }'
%PERL -e 'for my $i ((1..100)) { my $filename = "%LOGDIR/exist%TESTNUMBER.$i"; open(FH, "<", $filename) or die $!; (<FH> eq "to stay the same" and <FH> eq "") or die "incorrect $filename" ; close(FH) }'
```

### 2. Selection, skipping and failing

- **Selector.** Decision 3's order is unchanged. `precheck` applies when the case has a
  `<client><precheck>` that is not recognised; `postcheck` when it has a `<verify><postcheck>` that
  is not recognised, or any `<client><postcheck>`. A case whose checks are all recognised goes on to
  the later rows. `needs-perl` needs no change: it reads the command and the `<file>` parts only, so
  it never saw a check's `%PERL`, and a `%PERL` there still skips `needs-perl` first.
- **Precheck.** The runner performs it after making the case's folder and log directory and
  **before** it creates the `<file>` files and runs curl, as runtests orders them. The selector
  stays pure: it runs no action. A precheck with output skips the case
  `skip precheck:<output>`, the output's first line with CR and LF removed, for example
  `test241 skip precheck:Resolving IPv6 'ip6-localhost' did not work`. A failed `test610.pl` action
  prints nothing in Perl, so it is `skip precheck:precheck command error`; a failed `prepare` prints
  the system's error, so its output is the .NET exception's message. A bare `skip precheck` still
  means an unrecognised line. `UpstreamTestCaseResult.IsSkippedForAny` already compares the text
  before the first colon. The pass-rate file's skip table is to count the new reason on its own
  row, `precheck:<output>`. A listed case that skips `precheck` in either form is a regression:
  the guard's tolerated reasons do not include it.
- **Postcheck.** The runner performs it after curl has exited and the server halves' exchanges have
  ended, with `%LOGDIR/stdout<N>` and `stderr<N>` written, and **before** it reads the `--output`
  file or the upload and checks the verify section: form 9 rewrites the listing that
  `<datacheck>` is compared with, and cases 624 and 625 move the upload to the `upload.<N>` that
  `<upload>` is compared with. A failed postcheck is `fail postcheck`, the failed action in the
  failures file, and no verify section is checked. A case stopped at its timeout stays
  `fail timeout` and runs no postcheck.
- **Seam.** The actions go through an injected file-system seam in `Surl.Conformance.UnitLibrary`
  and, for the resolve, an injected resolver, so their unit tests use no disk and no DNS. The seam
  needs: whether a path is a file or a directory or nothing; read and write a file; create one
  directory; delete an empty directory; delete a file; move a file, replacing; get and set a
  last-write time; mark a file read-only and make it writable again.

### 3. The resolve

`resolve --ipv6 ip6-localhost` is played with the base class library: it passes when
`Socket.OSSupportsIPv6` is true (a property read; no socket is made) and
`Dns.GetHostAddressesAsync("ip6-localhost", AddressFamily.InterNetworkV6, cancellationToken)`
returns at least one address. A `false`, an empty answer or a `SocketException` gives the output
`Resolving IPv6 'ip6-localhost' did not work`, and the case skips, as runtests skips it. Cases 241
and 1083 therefore run only where the system resolves the name. On Stewart's Windows machine a
lookup of `ip6-localhost` through `System.Net.Dns` failed on 2026-12-03 (`No such host is known`),
so both are expected to skip there; Linux and macOS are unmeasured.

### 4. The `test610.pl` actions

Each action runs in turn and the first that fails ends the line, as the script's `die` does.

| Action | Does | Fails when |
| --- | --- | --- |
| `mkdir p` | creates the one directory `p` | `p` exists, or its parent does not (`Directory.CreateDirectory` alone would accept both) |
| `rmdir p` | deletes the empty directory `p` | `p` is not a directory, or is not empty |
| `rm p` | deletes the file `p` | `p` is not a file (`File.Delete` alone would accept a missing one) |
| `move a b` | moves the file `a` to `b`, replacing a file there | `a` is not a file, or `b` is a directory. Perl's `File::Copy::move` would move into such a directory; no case asks it to |
| `gone p` | changes nothing | a file or directory `p` exists |

### 5. `test613.pl prepare <directory>`

In this order, failing when `<directory>` exists or its parent does not:

| Entry | Content | Last write (UTC) | Read-only |
| --- | --- | --- | --- |
| `<directory>/asubdir/` | empty directory | left as made | no |
| `<directory>/plainfile.txt` | `Test file to support curl test suite` and a line feed (37 bytes) | 2000-01-01 12:00:00 (`946728000`) | no |
| `<directory>/emptyfile.txt` | nothing | 2000-01-01 12:00:00 | no |
| `<directory>/rofile.txt` | `Read-only test file to support curl test suite` and a line feed (47 bytes) | 2000-12-31 12:00:00 (`978264000`) | yes |

`rofile.txt` is written, then dated, then marked:

| Platform | Mark | Undo |
| --- | --- | --- |
| Windows | `File.SetAttributes(path, FileAttributes.ReadOnly)` | `File.SetAttributes(path, FileAttributes.Normal)` |
| Linux and macOS | `File.SetUnixFileMode(path, UserRead \| GroupRead \| OtherRead)` (`0444`) | `File.SetUnixFileMode` with read and write for user, group and others (`0666`) |

The two calls sit behind an `OperatingSystem.IsWindows()` guard, which the platform analyzer
requires. The script's `0666` and `0777` on the other entries are not applied: they keep the modes
they are made with, no byte Surl sends for them depends on it, and the rewritten listing masks
what differs. The Cygwin `chattr` calls have no counterpart.

**What the SFTP listing shows.** Today, on every platform, Surl's `longname` for any file starts
`-rw-r--r--` and its `ATTRS` permissions are `0100644` (`SftpReply`), so case 613's `-r-???????`
cannot match. [ADR-0198](ADR-0198-a-read-only-file-is-found-by-the-content-store-before-an-upload-and-refused-by-every-protocol.md)
and ADR-0054's Amendment 2 decide `-r--r--r--` and `0100444` for a read-only file, found on Windows
by the attribute and on Linux and macOS by the missing owner-write bit, which both marks above
satisfy whatever account runs the suite; BL-2321, BL-2322 and BL-2332 build it.

**Cleanup.** A case may leave `rofile.txt` read-only: case 1583 has no postcheck, and a timed-out
or failed run may not reach one. So when a case that ran `prepare` ends, however it ends, the
runner makes that `rofile.txt` writable again if it is still there, after the verify check.
Without it, Windows refuses the recursive delete of the run's folder and `DeleteBestEffort` leaves
it behind.

### 6. `test613.pl postprocess <directory> [<file> [<seconds>]]`

1. Make `<directory>/rofile.txt` writable, then delete it, `emptyfile.txt` and `plainfile.txt`, and
   the directory `asubdir`. A failure of any of these is ignored.
2. Delete `<directory>`. It fails the postcheck when the directory is missing or still holds
   anything.
3. With `<seconds>`: pass when `<file>` exists and its last-write time in whole Unix seconds is
   `<seconds>`, else fail; the file is not rewritten. Case 1446 gives `978264000`, `rofile.txt`'s
   time, which `--remote-time` must have set on `%LOGDIR/curl1446.out` after the directory has
   gone (1445 gives `946728000`).
4. With `<file>` alone, when it exists and is not empty: rewrite it as the canonical listing below.
   With neither (case 615), or a missing or empty file, change nothing.

The rewrite reads the file as Latin-1 lines. Each line is matched, without its line feed, against
`^(.)(..).(..).(..).\s*(\S+)\s+\S+\s+\S+\s+(\S+)\s+(\S+\s+\S+\s+\S+)\s+(.*)$`, with
`RegexOptions.ECMAScript` so `\s` and `\S` are ASCII as Perl reads these bytes. (Corrected in
BL-2341, decided by Claude under Stewart's delegation: as first written the pattern lacked the `.`
before the first `\s*`, so the permissions' tenth character was read as the link count. The script
at the tag has it.)

| First character | Becomes |
| --- | --- |
| `d`, name (group 8) `.` or `..` | dropped |
| `d` | `d?????????    N U         U               N ???  N NN:NN <name>` |
| `-` | groups 1 and 2, `???????`, group 5 right-aligned in 5 columns, ` U         U `, group 6 right-aligned in 15 columns, a space, group 7 as written, a space, group 8 |
| anything else, or no match | kept as it was |

Each rewritten line ends with a line feed. The lines are then sorted, stably and ordinally, by
what follows their first 57 characters (the name in a canonical line; empty for a shorter line) and
written back to the file. Two differences from the script, neither reached by a line Surl sends:
Perl, on a line that does not match, reuses the previous line's captures, and C# keeps the line;
and Perl's `%5d` and `%15d` convert a non-number, where C# right-aligns the text.

### 7. What stays skipped

38 cases at the tag have a `<precheck>` or a `<postcheck>` (every file in `data/` searched,
2026-12-03). 23 have only recognised ones: the 22 of forms 1 to 9 (8, 241, 608, 610-615, 624, 625,
627, 638, 639, 762, 1082, 1083, 1443, 1444, 1446, 1583, 1683) and 1445. The other 15:

| Cases | Line | Reason once forms 1 to 9 are built |
| --- | --- | --- |
| 307 | precheck: `test307.pl %CURL`, a script that runs curl | `precheck` |
| 1085 | precheck: `%RESOLVE --ipv6 ::1`; it names no server, so recognising it would only change the reason | `precheck` |
| 1291 | precheck: a Perl loop writing a `-K` file, redirected; no server | `precheck` |
| 2072 | precheck: a Perl test of `$^O`; its server is `file` | `precheck` |
| 1013, 1014, 1022, 1023 | postcheck: `test1013.pl` or `test1022.pl` against `../curl-config`, a file of upstream's build tree that a run here does not have; no server | `postcheck` |
| 1026, 1027 | postcheck: a Perl line count over curl's `--manual` or `--help` output; no server | `postcheck` |
| 518, 537, 678, 1960 | precheck: `%LIBTESTS lib%TESTNUMBER check` | `libtest`, which applies first |
| 1182 | shell commands and `grep` | `disabled-upstream`, which applies first |

1445's checks are forms 8 and 9, but its only server is `file`, so it moves from `precheck` to
`no-server-half`. On the current table's counts, `precheck` falls from 19 to 4 and `postcheck`
from 14 to 6. None of the 22 skips for another of decision 3's reasons under a reference build that
has `sftp` and `IPv6` as the Windows x64, Linux and macOS pins do: they name only the features
`cookies` (8), `IPv6` (241, 1083) and `http` (1683), and no `<servercmd>` or strip line.

### Consequences

- Each of the 22 gets a verdict or, for 241 and 1083, a `precheck:` skip where the name does not
  resolve. A verdict need not be a pass. From the code and ADRs, unmeasured: 613 fails until the
  read-only listing is built; 615 (curl exit 9 uploading over `rofile.txt`) until BL-2321 and
  BL-2323 refuse it; and 614 sends `chmod 444`, which Surl answers `OP_UNSUPPORTED` (ADR-0054
  decision 10), so it is expected to fail while that stands. (Since 2026-12-10, BL-2593: ADR-0054 Amendment 3,
  BL-2363, answers `chmod 444` `OK`, so 614 no longer fails for that reason.) BL-2343 records the verdicts and
  files what fails.
- Only the exact forms above are played. A new tag or a new form is a new amendment.

## Amendment (2026-12-26, BL-3028): `osx-x64` has a passing list

Decided by Claude under Stewart's delegation. Decision 5 now covers `osx-x64` too: it has a
`upstream-test-cases-passing.osx-x64.txt`, a row in the current table and, from the next release, releases rows. The
list comes from the release workflow's `Conformance against the published osx-x64` job (CI run 52016721896, commit
`af88bd80`), so that job now fails when a listed case stops passing. `linux-arm64` and `win-arm64` run the same job
and have no list yet.

## Amendment (2026-12-26, BL-3031): `linux-arm64` and `win-arm64` have passing lists

Decided by Claude under Stewart's delegation. Decision 5 now covers `linux-arm64` and `win-arm64` too, ending the BL-3028
amendment's "no list yet": each has a passing list and a row in the current table, from the release workflow's
conformance jobs (CI run 52032447083, commit `e8c3fc95`, same results as CI run 52025704593), so those jobs now fail
when a listed case stops passing.

## Amendment (2026-12-30, BL-3199): the `rtsp` server half is composed

Decided by Claude under Stewart's delegation. It replaces point 2 of the 2026-11-27 amendment (BL-1856).

1. **The `rtsp` half** is `Surl.Protocol.Rtsp`'s `RtspUpstreamTestCaseServer` on `127.0.0.1`, composed
   by `UpstreamTestCaseServerHalves` for `%RTSPPORT`. It reads each request with Surl's RTSP head
   reader and its `Content-Length` body, and answers as upstream's `tests/server/rtspd.c` at tag
   `curl-8_21_0` does: the case's `<data>`, or `<dataNUM>` for a Request-URI number over 10000,
   verbatim; the next part after one containing `swsbounce`; the connection closed after one
   containing `swsclose` and after an empty or absent one.
2. **Not implemented:** `rtspd`'s `rtp:` server command, so case 571 stays skipped
   `servercmd-unsupported:rtp:`. No server half is composed for `rtsp-ipv6`, which no case at the tag names.
3. **Why it is Surl's own code and not the HTTP half:** a protocol server references no other, and
   the RTSP head reader (`HttpMessageProtocol.Rtsp10`) is what the case measures.

## Amendment (2026-12-31, BL-3183): test 1286's sorted-list strip line is applied

Decided by Claude under Stewart's delegation. It replaces decision 4's closing paragraph about test 1286
and the alternative "Translating the one complex `<strippart>` (test 1286) into C#".

1. **The form** `if(s/P//) { $_ = $1 . join('J', map { s/a/b/; ...; $_ } sort split(/S/, $2)) . $3; }` joins the
   subset. A line `P` matches becomes group 1; group 2 split at `S` with its trailing empty items dropped (as
   Perl's `split` drops them), sorted by character code, each item rewritten by the `s///` operations and joined
   with `J`; then group 3. A line `P` does not match is unchanged. `UpstreamTestCaseStripSortedList` applies it,
   and, as before, only to the received bytes, as runtests does with `<strippart>`.
2. **Why, although one case uses it:** skipping it left a Digest exchange of upstream curl unchecked (gap finding
   GF-0009). It is not a second oracle: every step is what the line itself says, the operations are read from the
   case and not written into the runner, and the case's `<protocol>` bytes still judge the result.
3. Any other use of `map`, `sort`, `split` or `join` stays unsupported and skips `strippart-unsupported`; no line
   at tag `curl-8_21_0` is left outside the subset.

## Amendment (2026-12-31, BL-3186 and BL-3204): `upgrade` and `rtp:` are played

Decided by Claude under Stewart's delegation. Both follow upstream's test servers at tag `curl-8_21_0`.

1. **`upgrade`** (HTTP half, as `tests/server/sws.c`): a request with an `Upgrade` field (and, under
   `auth_required`, an `Authorization` field) gets its reply part with its body left unframed. Unless the reply
   closes the connection, every byte that follows is recorded until the client closes or one second passes on the
   exchange's clock with no bytes. The connection is then closed. No check changed: the case's `<protocol>` judges
   the request and the WebSocket frames together.
2. **`rtp:`** (RTSP half, as `tests/server/rtspd.c`): each line naming the chosen part adds, after the reply,
   `$`, the channel, the 16-bit length `size + size_err`, then `size` bytes of `$_1234\n\0Rsdf` repeated. It
   replaces item 2 of the BL-3199 amendment for case 571.
