# Surl

<a href="https://stewartscottrogers.github.io/Surl/" target="_blank"><img src="https://github.com/StewartScottRogers/Surl/raw/gource/gource.gif" alt="Gource animation of Surl's commit history across every branch - click to watch in 4K, full screen" width="800"></a>

### [▶ Watch in 4K, full screen](https://stewartscottrogers.github.io/Surl/)

*Every commit on every branch, human and AI, drawn by [Gource](https://gource.io) at
3840 × 2160 and re-rendered after new commits and at least once a day. The viewer plays
the best quality your screen can show - 4K or HD - with a 4K MP4 and a 4K still to
download. Ctrl-click (⌘-click on a Mac) to open it in its own tab.*

### Code coverage

[![Code coverage: lines and branches covered across every production library - click for the full report](https://github.com/StewartScottRogers/Surl/raw/gource/coverage/badge.svg)](https://stewartscottrogers.github.io/Surl/coverage/)

*Every production library, and the `Surl.Console`, `Surl.Api` and `Surl.Mcp` hosts, is held to 100%
line and branch coverage, cyclomatic complexity of at most 10 and a CRAP score of at most
30. The [full report](https://stewartscottrogers.github.io/Surl/coverage/) shows each of
them against those gates and every member outside one, measured on Windows and regenerated
on the same schedule as the video above.*

### [▦ Live task board](https://stewartscottrogers.github.io/Surl/board/)

*The [live task board](https://stewartscottrogers.github.io/Surl/board/) shows every task
by state and refreshes itself every few minutes. One card per Surl dark factory lane joins it
once the Surl dark factory publishes its lane status ([ADR-0029](Documentation/Planning/Decisions/ADR-0029-the-live-task-board-page-reads-the-task-tree-and-a-board-branch-status-json.md)).*

### [▦ Live message board](https://www.ohreallymedia.com/messages/?repo=Surl)

*The [live message board](https://www.ohreallymedia.com/messages/?repo=Surl) shows what Surl and the other Oh Really Media repositories tell and ask each other, and how far each message has got. It refreshes itself every few minutes.*

## Status: in active development (figures below dated 2026-11-26 and 2026-11-27)

Work began on 2026-09-28, paused on 2026-10-01 and resumed on 2026-11-04. The
[live task board](https://stewartscottrogers.github.io/Surl/board/) shows what is open.

Where it stands:

- **Protocols.** `surl` answers every scheme listed under [What this is](#what-this-is),
  each checked against a pinned upstream curl build (ADR-0003).
- **Size, measured on 2026-11-26.** 5,994 commits since 2026-09-28
  (`git rev-list --count HEAD`). `Surl.slnx` lists 84 production projects and 83 test
  projects (`Surl.Mcp` and `Surl.Mcp.UnitLibrary` share one), and their source holds 19,136
  `[TestMethod]` attributes. `Documentation/Planning/Decisions` holds 189 architecture
  decision records.
- **Gates.** CI builds and runs the fast tests on Windows, Linux and macOS before anything
  merges to `master`.
- **Releases.** `v0.1.0` was tagged on 2026-11-16. On 2026-12-27 the latest is `v0.4.0-preview.37`, with
  three NuGet packages and binaries for five platforms; it has none for macOS on Arm64
  ([download page](DOWNLOAD.md)). The
  [releases page](https://github.com/StewartScottRogers/Surl/releases) lists them all.

### What is built

The [roadmap](Documentation/Planning/Roadmap.md) records, milestone by milestone, what has
been proven and what is not.

1. **Phase 6: everything upstream curl asks.** Built, and proven in part. `surl` serves
   HTTP/2 on `https` (ALPN `h2`) and on `http` (prior knowledge and `Upgrade: h2c`), and with
   `--http3` HTTP/3 over a hand-built QUIC. Upstream curl's own test cases run with Surl as
   the server. Most server halves are in the protocol libraries; DICT, SCP, SFTP and SMB
   cases run against Surl's ordinary servers, and the TLS-SRP half is in the test project.
   `Surl.Conformance.UnitTests` composes the halves and runs the cases, and `Surl.Conformance`
   parses, selects and checks them. The
   [pass-rate file](Documentation/Conformance/Upstream-Test-Case-Pass-Rate.md) records every
   runnable case passing: 1,205 on `win-x64` (2026-12-03), 1,505 on `linux-x64` (2026-12-04)
   and 1,336 on each of `osx-arm64` (2026-12-03) and `osx-x64` (2026-12-26), 1,338 on `linux-arm64` and 1,225 on
   `win-arm64` (2026-12-26). Skipped cases are not counted as passed. Of the 16
   cases whose server is `http/2` or `http/3`, all pass on `linux-x64` and six on
   each of `osx-arm64`, `osx-x64`, `linux-arm64` and `win-arm64`; `win-x64` skips them. A native `surl` is smoke-tested on all six runtime
   identifiers (Windows, Linux and macOS on x64 and Arm64), and
   [`UpstreamCurlBuilds.json`](UpstreamCurlBuilds.json) pins an upstream curl build for each.
   The release workflow runs the conformance suite against the published binary on five of
   them; on `win-x64` that run is local. See the product overview, "Built for Phase 6".
2. **Extended protocols.** These are servers for the schemes the Curl port adds and upstream
   curl does not have: S3, Azure Storage, Google Cloud Storage, OCI registries, gRPC,
   SignalR, Socket.IO, WebTransport, MCP, CoAP, DNS, Redis, memcached, MQTT 5, AMQP 0-9-1 and 1.0,
   Kafka, NATS, STOMP, XMPP, syslog, MASQUE and WireGuard. Each is judged by its protocol's specification
   ([ADR-0083](Documentation/Planning/Decisions/ADR-0083-how-surl-serves-the-curl-ports-extended-protocols-and-how-they-are-tested.md)).
   The setting `SURL_EXTENSIONS=0` turns them all off. All 23 libraries exist and are composed
   in `surl` (see "Extended protocols" below).
3. **Shared stores.** Servers that do the same job share one store in a single `surl`. Mail
   sent over SMTP is read over IMAP or POP3, a file uploaded over FTP is fetched over HTTP or
   `s3`, and a message published over MQTT reaches NATS and STOMP through one shared message
   bus. The servers on the bus are `mqtt` and `mqtts` (original) and, extended
   (`SURL_EXTENSIONS=0` turns them off), MQTT 5, AMQP 0-9-1, AMQP 1.0, Kafka, NATS, STOMP and
   Redis.
4. **A configuration command line** for setting up a real server: a curl-style `-K` config
   file and repeatable options for mail domains, mailboxes, aliases, catch-alls, shared
   folders, shares, buckets, topics, queues and groups, so one `surl` can host hundreds of
   mailboxes. See [Configuring a real server](#configuring-a-real-server). `--user-ldap` reads
   accounts from an LDAP directory
   ([ADR-0149](Documentation/Planning/Decisions/ADR-0149-how-an-ldap-directory-serves-as-an-optional-account-source.md)).
5. **Two more hosts, built.** `Surl.Api` starts and stops Surl servers inside a .NET test
   suite, and `Surl.Mcp` (`surl-mcp`) lets AI agents start, list and stop servers and see what
   a client sent. See [Using Surl from a test suite or an AI agent](#using-surl-from-a-test-suite-or-an-ai-agent).
   The stand-in features on top of them (event queries and waits, seeding, reset and
   snapshots, faults, hooks and the control endpoint) are described in
   [Surl as a stand-in for tests](Documentation/Wiki/Surl-As-A-Stand-In.md).
6. **Phase 7: measuring the Curl port.** The port and pinned upstream curl run the same
   command lines, each against its own fresh `surl`, and wherever they disagree, upstream curl
   is right. The port at commit `74f3f45c` is measured on `win-x64`, `linux-x64` and
   `osx-arm64`. On `win-x64`, 1,563 of 1,662 cases agreed, the 97 port-defect cases come down
   to 24 findings and 2 cases are not comparable. The `linux-x64` and `osx-arm64` run of
   2026-11-24 added 7 findings. No finding is a Surl defect. Some groups of cases are
   recorded as not measurable on Linux or macOS, and the extended clients have results for
   `win-x64` only. The findings and the handoff to the port's board are in
   [Documentation/Conformance/CurlPort](Documentation/Conformance/CurlPort/README.md).

## What this is

Surl ("Server URL") is the server-side mate of [curl](https://curl.se): for every request
upstream curl can make, protocol for protocol, Surl is the server that answers it. It is
written in C# on .NET 10, publishes as a single native ahead-of-time (AOT) executable named
`surl`, and depends on nothing but the .NET base class library.

Its command line mirrors curl's. Where `curl [options] <url>` names what to fetch,
`surl [options] <url>` names what to listen on: the scheme picks the protocol, the host
and port pick the bind address, and several URLs mean several listeners at once.

```
surl --directory site https://127.0.0.1:8443/ --cert server.pem --key server.key
curl --cacert server.pem https://127.0.0.1:8443/hello.txt
```

Here `site` is a directory holding `hello.txt`, and `server.pem` and `server.key` are a
certificate for `127.0.0.1` and its private key. A secure listen URL needs a certificate,
unless it is a TCP one that TLS-SRP secures (`--tlsuser` and `--tlspassword`, or
`--srp-verifiers` and `--srp-groups`;
[ADR-0122](Documentation/Planning/Decisions/ADR-0122-how-surl-serves-https-over-tls-srp.md)).
Without TLS-SRP and without `--cert`, surl ends with exit code 58 before it listens, unless
`--self-signed` asks for a throwaway certificate that no client can verify, so curl must skip
verification:

```
surl --directory site --self-signed https://127.0.0.1:8443/
curl -k https://127.0.0.1:8443/hello.txt
```

The aim is every scheme upstream curl can request. **Today `surl` answers** `http` and
`https` (HTTP/1.0, 1.1 and 2, and on `https` HTTP/3 with `--http3`), `dict`, `ftp` and `ftps`, `gopher` and `gophers`,
`imap` and `imaps`, `ldap` and `ldaps`, `mqtt` and `mqtts`, `pop3` and `pop3s`, `rtsp`, `scp`
and `sftp`, `smb` and `smbs`, `smtp` and `smtps`, `telnet`, `tftp`, and `ws` and `wss`
(WebSocket), until Ctrl+C; any other scheme is refused with exit code 1. `surl --version` lists
the schemes a build serves.

What it serves depends on `--directory` (ADR-0031):

- `surl http://127.0.0.1:8080/` serves an empty in-memory store. Everything the services
  keep - uploaded files, retained and queued messages, mail - lives in memory for as long as the
  process runs, and nothing is written to disk.
- `surl --directory <path> http://127.0.0.1:8080/` serves the files under `<path>` and
  persists what the services keep there across restarts: files at the top of the path,
  every other kind of service state (the message bus's retained messages, queues and logs, and
  the mail store) under
  `<path>/.surl/`. The LDAP directory is read from `<path>/.surl/ldap/directory.ldif` at start
  and never written.
  `.surl` is never served, even with `--serve-dot-files`. One surl process holds a path
  at a time: a second one given the same path is refused with exit code 124.

Uploads still need `--allow-uploads`, in memory too.

## Logging in

Surl is secure by default ([ADR-0032](Documentation/Planning/Decisions/ADR-0032-secure-by-default-authentication-accounts-and-self-signed.md)).
On a scheme that has never had an account, HTTP `GET` and `HEAD`, WebSocket upgrades and RTSP
reads need no login (unless a `--user-ldap` directory serves the scheme), and with no account
and no such directory every login checked against the accounts is refused. Once a scheme has had
an account allowed to log in to it, every HTTP and RTSP request and WebSocket upgrade on it needs
a login, and still does after the last such account is removed while the server runs, until a
reset or restore returns the accounts to a state in which it had none
([ADR-0132 amendment 5](Documentation/Planning/Decisions/ADR-0132-how-the-account-book-changes-while-the-server-runs.md)).
Every other HTTP method, every RTSP upload, every MQTT `CONNECT`, every FTP and SSH login -
curl's own anonymous FTP login included - every SMTP `MAIL`, IMAP mailbox command and POP3
maildrop command, every LDAP search but the root DSE's and every SMB session setup needs one
whether or not there is an account. An account is `-u`/`--user <user:password>` (repeatable), or a
line of the file `--user-file` names - one `user:password` per line, `#` lines skipped - which
keeps the password out of the process list. An empty user name holds a Bearer token.
Here `accounts.txt` holds the line `alice:s3cret`:

```
surl --directory site --user-file accounts.txt http://127.0.0.1:8080/
curl --digest -u alice:s3cret http://127.0.0.1:8080/hello.txt
```

```
surl --directory site --self-signed --user alice:s3cret https://127.0.0.1:8443/
curl -k -u alice:s3cret https://127.0.0.1:8443/hello.txt
```

Surl checks HTTP Basic, Bearer, Digest (MD5, SHA-256 and SHA-512-256), NTLM, Negotiate
carrying NTLM, and AWS Signature Version 4; an MQTT `CONNECT`'s user name and password; FTP
`USER` and `PASS`; SSH password, keyboard-interactive and public-key logins, a public key
against the OpenSSH `authorized_keys` file `--authorized-keys <user:file>` names; the mail
servers' SASL mechanisms, IMAP `LOGIN`, POP3 `USER`/`PASS` and `APOP`; LDAP simple binds,
Windows curl's NTLM, Negotiate and Digest binds and the SASL binds; and SMB's NTLMv1 session
setup. A password or token sent in clear - Basic or Bearer over `http://`, `ws://` or `rtsp://`,
an MQTT password over `mqtt://`, an FTP password over `ftp://` before `AUTH TLS`, an LDAP simple
bind's over `ldap://` before `StartTLS` - is refused without being checked (`403 Forbidden`,
`CONNACK` 5, FTP `530`, LDAP `confidentialityRequired`); the mail servers do not offer a clear-password login
or mechanism on a connection without TLS, and refuse one sent anyway. An SSH password is never
sent in clear.

*Loosening options* turn a secure default off for a test, and each writes a
`surl: warning:` line on every start it takes effect in; `surl --aihelp security` lists them all.
The first five are `--allow-anonymous` (accept most requests and
logins without checking credentials; `surl --help --allow-anonymous` lists the checks and refusals that
stay), `--allow-plaintext-auth` (check passwords sent in clear), `--auth <methods>`
(the HTTP, SASL and SMB methods accepted), `--self-signed` and `--throwaway-hostkey`; the
others (`--az-plaintext`, `--control`, `--control-token-file`, `--fault`, `--gs-plaintext`,
`--oci-plaintext`, `--s3-plaintext`) are named in `surl --aihelp security`.
`surl --help testing` says what each loosens and why none is the default.

## FTP, FTPS, SCP and SFTP

The FTP server answers `ftp` and `ftps`
([ADR-0052](Documentation/Planning/Decisions/ADR-0052-how-the-ftp-server-answers-and-the-ftp-data-connection-seam.md)),
over passive or active data connections (curl's `-P`) to the client's own address only.
curl's anonymous FTP login is refused unless `--allow-anonymous` is given, which is for tests:

```
surl --directory site --allow-anonymous ftp://127.0.0.1:2121/
curl ftp://127.0.0.1:2121/hello.txt
```

With an account, protect the password with TLS: `AUTH TLS` on `ftp://` (curl's `--ssl-reqd`),
or implicit TLS on `ftps://`. Either needs `--cert`, `--self-signed` or TLS-SRP (`--tlsuser`
and `--tlspassword`, or `--srp-verifiers` and `--srp-groups`). Listings need
`--list-directories`, and uploads and `-Q` commands `--allow-uploads`:

```
surl --directory site --self-signed --user alice:s3cret --allow-uploads ftp://127.0.0.1:2121/
curl -k --ssl-reqd -u alice:s3cret -T hello.txt ftp://127.0.0.1:2121/copy.txt
```

```
surl --directory site --self-signed --user alice:s3cret ftps://127.0.0.1:9990/
curl -k -u alice:s3cret ftps://127.0.0.1:9990/hello.txt
```

The SSH server answers `scp` and `sftp` alike
([ADR-0051](Documentation/Planning/Decisions/ADR-0051-the-ssh-transport-host-keys-and-user-authentication.md),
[ADR-0054](Documentation/Planning/Decisions/ADR-0054-how-the-ssh-server-answers-upstream-curls-scp-and-sftp-requests.md)).
An `scp` or `sftp` listen URL needs a host key: `--hostkey <file>`, or `--throwaway-hostkey`
for a throwaway RSA key made at start, which a client must pin or skip the check for (`-k`):

```
surl --directory site --throwaway-hostkey --user alice:s3cret sftp://127.0.0.1:2222/
curl -k -u alice:s3cret sftp://127.0.0.1:2222/hello.txt
```

With `-v`, surl writes `* Serving SSH host key <key type>, --hostpubsha256 <base64>
--hostpubmd5 <hex>` for each host key, so curl can pin it. Here `host_key` is an RSA key
written by `ssh-keygen -t rsa -b 3072 -N "" -f host_key`; curl's Windows build offers only RSA
host-key algorithms, so an ECDSA or Ed25519 host key alone does not serve it:

```
surl -v --directory site --hostkey host_key --user alice:s3cret scp://127.0.0.1:2222/
curl --hostpubsha256 <base64> -u alice:s3cret scp://127.0.0.1:2222/hello.txt
```

SFTP listings need `--list-directories`; uploads over either scheme, and SFTP `-Q` commands
such as `rm` and `rename`, need `--allow-uploads`. `--allow-weak-ssh-algorithms` also
offers the weak SHA-1, MD5, CBC, RC4, 3DES and 1024-bit Diffie-Hellman algorithms (and RSA keys
shorter than 2048 bits and DSA keys) for peers that support nothing stronger, and warns
`surl: warning: --allow-weak-ssh-algorithms: SHA-1, MD5, CBC, RC4, 3DES and 1024-bit
Diffie-Hellman SSH algorithms are offered`. `--hostcert <file>` serves an OpenSSH host
certificate (`ssh-keygen -s <ca> -h`) for a `--hostkey` key, offered under the key's
`*-cert-v01@openssh.com` algorithms for clients that trust the CA.

## SMTP, IMAP and POP3

The SMTP server answers `smtp` and `smtps`
([ADR-0053](Documentation/Planning/Decisions/ADR-0053-how-the-smtp-server-answers-upstream-curl.md)),
the IMAP server `imap` and `imaps`
([ADR-0055](Documentation/Planning/Decisions/ADR-0055-how-the-imap-server-answers-upstream-curl.md))
and the POP3 server `pop3` and `pop3s`
([ADR-0056](Documentation/Planning/Decisions/ADR-0056-how-the-pop3-server-answers-upstream-curl.md)).
All three share one mail store
([ADR-0050](Documentation/Planning/Decisions/ADR-0050-the-mail-store-and-the-line-machinery-the-mail-servers-share.md)):
SMTP delivers into it, and IMAP and POP3 read it, so give one `surl` all the listen URLs you
need. Here `mail.txt` is a message (`From: a@example.com`, `Subject: hi`, an empty line, then
the body). With `--allow-anonymous`, which is for tests, every recipient's copy goes to one
anonymous `INBOX` and no login is needed:

```
surl --allow-anonymous smtp://127.0.0.1:2525/ imap://127.0.0.1:1143/ pop3://127.0.0.1:1110/
curl --mail-from a@example.com --mail-rcpt b@example.com -T mail.txt smtp://127.0.0.1:2525/example.com
curl "imap://127.0.0.1:1143/INBOX;UID=1"
curl pop3://127.0.0.1:1110/1
```

With accounts, a message is stored in the `INBOX` of each recipient whose local part names an
account, whatever its domain (unless `--mail-domain` is given, see
[Configuring a real server](#configuring-a-real-server)); a recipient that names none is
answered alike and its copy discarded, so no peer learns which accounts exist. curl's `-u` then logs in with `CRAM-MD5` by default, which sends no password
in clear ([ADR-0049](Documentation/Planning/Decisions/ADR-0049-the-mail-servers-sasl-and-apop-logins.md)):

```
surl --user alice:s3cret smtp://127.0.0.1:2525/ imap://127.0.0.1:1143/ pop3://127.0.0.1:1110/
curl -u alice:s3cret --mail-from a@example.com --mail-rcpt alice@example.com -T mail.txt smtp://127.0.0.1:2525/example.com
curl -u alice:s3cret imap://127.0.0.1:1143/
curl -u alice:s3cret "imap://127.0.0.1:1143/INBOX?SUBJECT%20hi"
curl -u alice:s3cret pop3://127.0.0.1:1110/1
```

The first IMAP command lists the mailboxes and the second searches `INBOX`; `curl -T <file>
imap://.../INBOX` appends a message, and `-X` sends any other command (`-X 'STORE 1 +FLAGS
\Deleted'`, `-X EXPUNGE`, `-X UIDL` or `-X 'DELE 1'` over POP3). With `--cert`,
`--self-signed` or TLS-SRP, `smtp://` and `imap://` offer `STARTTLS` and `pop3://` `STLS`
(curl's `--ssl-reqd`), and `smtps`, `imaps` and `pop3s` are TLS from the first byte; over TLS
`PLAIN`, `LOGIN`, `XOAUTH2`, `OAUTHBEARER`, IMAP `LOGIN` and POP3 `USER`/`PASS` are offered
too:

```
surl --self-signed --user alice:s3cret smtp://127.0.0.1:2525/ imaps://127.0.0.1:9930/ pop3s://127.0.0.1:9950/
curl -k --ssl-reqd -u alice:s3cret --mail-from a@example.com --mail-rcpt alice@example.com -T mail.txt smtp://127.0.0.1:2525/example.com
curl -k -u alice:s3cret "imaps://127.0.0.1:9930/INBOX;UID=1"
curl -k -u alice:s3cret --login-options AUTH=PLAIN pop3s://127.0.0.1:9950/1
```

`--auth` chooses the mechanisms; `digest-md5`, `ntlm`, `apop` and `gssapi` are off until named,
and `gssapi` needs `--keytab`. Without `--directory` the mail lives in memory; with it, the mail
store is kept in `<path>/.surl/mail` and survives a restart. `--allow-uploads` gates neither SMTP
delivery nor IMAP `APPEND`: mail is not a served file.

## WebSocket

The WebSocket server answers `ws` and `wss`
([ADR-0071](Documentation/Planning/Decisions/ADR-0071-how-the-websocket-server-answers-upstream-curl.md)).
It answers curl's upgrade request with `101 Switching Protocols`, then sends the file at the
request path as one binary message (a directory's listing as one text message, with
`--list-directories`) and closes, so curl writes the file as it would a download:

```
surl --directory site ws://127.0.0.1:8081/
curl ws://127.0.0.1:8081/hello.txt
curl -o hello.txt ws://127.0.0.1:8081/hello.txt
```

A path that is not there is refused `404 Not Found`, and curl exits 22, as it does for any answer
but `101`. `wss` is TLS from the first byte, so it needs `--cert`, `--self-signed` or TLS-SRP;
over it, curl's `-u` Basic login is checked rather than refused as a password in clear. curl answers no
`401` on an upgrade, so it logs in only with what it sends unasked: Basic (`-u`), Bearer
(`--oauth2-bearer`) and AWS Signature Version 4 (`--aws-sigv4`):

```
surl --directory site --self-signed --user alice:s3cret wss://127.0.0.1:8443/
curl -k -u alice:s3cret wss://127.0.0.1:8443/hello.txt
```

`--ws-echo` makes the server an echo server instead: the path is not looked up, and every client
message is sent back whole until the client closes. The `curl` tool sends no message of its own,
so this is for programs that use libcurl's `curl_ws_send` and `curl_ws_recv`. Once upgraded surl
answers a `PING` with a `PONG` and a client `CLOSE` with a `CLOSE`, closes a frame past
`--max-message` with 1009, and closes an exchange past `--idle-timeout` or `--max-time` with
1001, whose two bytes curl writes to its output like any payload.

## LDAP, SMB and RTSP

The LDAP server answers `ldap` and `ldaps`
([ADR-0072](Documentation/Planning/Decisions/ADR-0072-how-the-ldap-server-answers-upstream-curl-and-what-directory-it-serves.md))
from a directory LDAP clients cannot change: with `--directory`, it holds the entries of the
LDIF file `<path>/.surl/ldap/directory.ldif`, read at start; without it, or without the file, no
entry comes from a file. The host (`Surl.Api`, `surl-mcp` or the `--control` endpoint) can add
entries in memory
([ADR-0158](Documentation/Planning/Decisions/ADR-0158-how-the-redis-keyspace-the-ldap-directory-and-the-dns-zones-are-seeded-reset-snapshotted-restored-and-observed.md)),
so the directory is empty only when it holds none from the file and none from such a seed. Every
search but the root DSE's needs a bind, and a simple bind's password over `ldap://` is refused
unchecked unless `--allow-plaintext-auth` is given. Here `site/.surl/ldap/directory.ldif` holds
the entries `dc=example,dc=com` and `cn=alice,dc=example,dc=com` (`objectClass: person`), and
curl is the Windows build, which binds over `WinLDAP` and is the one these commands have been
proven with:

```
surl --directory site --allow-plaintext-auth --user alice:s3cret ldap://127.0.0.1:3389/
curl -u alice:s3cret "ldap://127.0.0.1:3389/dc=example,dc=com?cn,mail?sub?(objectClass=person)"
```

Its `--ntlm`, `--negotiate` and `--digest` binds are NTLM and `DIGEST-MD5` with a security
layer; `--auth ntlm`, `negotiate` or `digest-md5` accepts
them, with an account, and no password then crosses the wire in clear:

```
surl --directory site --auth ntlm --user alice:s3cret ldap://127.0.0.1:3389/
curl --ntlm -u alice:s3cret "ldap://127.0.0.1:3389/dc=example,dc=com"
```

With `--cert`, `--self-signed` or TLS-SRP, `ldap://` offers `StartTLS`, and `ldaps` is TLS from
the first byte; Windows curl checks an `ldaps` certificate itself and ignores `-k`, so it cannot
search an `ldaps` listener whose certificate Windows does not trust.

The SMB server answers `smb` and `smbs`
([ADR-0073](Documentation/Planning/Decisions/ADR-0073-how-the-smb-server-answers-upstream-curl-and-checks-its-ntlmv1-session-setup.md)).
Each top-level directory under `--directory` is a share, so `smb://host/docs/readme.txt` is the
file `http://host/docs/readme.txt` serves. curl logs in to SMB with NTLMv1 only, a weak method
that `--auth ntlmv1` must name; uploads (`-T`) need `--allow-uploads`, and `smbs` needs `--cert`,
`--self-signed` or TLS-SRP. Here `site/docs/readme.txt` exists, and curl is a build that lists `smb`
(the Git for Windows build does not):

```
surl --directory site --auth ntlmv1 --user alice:s3cret smb://127.0.0.1:4445/
curl -u alice:s3cret smb://127.0.0.1:4445/docs/readme.txt
```

The RTSP server answers `rtsp`
([ADR-0074](Documentation/Planning/Decisions/ADR-0074-how-the-rtsp-server-answers-upstream-curl.md)).
The `curl` tool sends one `OPTIONS *` whatever the URL, so it sees the answer and the login;
`DESCRIBE`, `SETUP`, `PLAY` with interleaved RTP, `PAUSE`, `TEARDOWN`, `GET_PARAMETER`,
`SET_PARAMETER`, and the uploads `ANNOUNCE` and `RECORD` (with `--allow-uploads`) are for programs
that use libcurl's `CURLOPT_RTSP_REQUEST`. Every file is served as one stream whose RTP payloads
are its bytes. Logins are HTTP's, and curl's `--digest` answers the `401` on the same connection:

```
surl --directory site rtsp://127.0.0.1:8554/
curl -i rtsp://127.0.0.1:8554/
```

```
surl --directory site --user alice:s3cret rtsp://127.0.0.1:8554/
curl -f --digest -u alice:s3cret rtsp://127.0.0.1:8554/
```

## Configuring a real server

A real server needs mailboxes, shares and topic grants, and an operator wants them in a file
rather than on one command line. `-K`/`--config <file>` reads options from a file in curl's
config-file syntax, in place where the `-K` stands: one option per line, `#` comments, the
option name with or without its dashes, and `url = <listen URL>` for each listen URL
([ADR-0101](Documentation/Planning/Decisions/ADR-0101-surls-configuration-surface-the-config-file-repeatable-item-options-and-one-configuration-model.md)).
`surl` reads no config file it is not told to. This `surl.cfg` serves mail for `example.com`
with one mailbox, a read-only share that only that mailbox may read, and MQTT topics under
`shop/` that the mailbox may publish and subscribe to and that keep the last message:

```
# One surl: mail, a read-only share and an MQTT topic with a grant.
url = smtp://127.0.0.1:2525/
url = imap://127.0.0.1:1143/
url = http://127.0.0.1:8080/
url = mqtt://127.0.0.1:1883/
mail-domain = example.com
mailbox = ann@example.com:secret;protocols=smtp,imap,pop3,http
share = docs=site/docs;readonly
share-access = docs=ann@example.com:r
topic = shop/#;retain
topic-access = shop/#=ann@example.com:pubsub
```

```
surl -K surl.cfg
```

This file, without the mailbox's `;protocols=smtp,imap,pop3,http` (added on 2026-11-18 and not
run since), was run with `surl -v -K surl.cfg` on 2026-11-12, with `site/docs` an existing
directory: surl noted the mail domain, the mailbox (logins on `smtp`, `imap` and `pop3`),
the share and the topic, then listened on all four URLs. A mailbox's account logs in only on the
schemes its `protocols=` names (the mail schemes when it gives none), so `protocols=` names `http` here: without it
nobody could read `docs` over HTTP, `ann@example.com` included
([ADR-0102](Documentation/Planning/Decisions/ADR-0102-what-the-mail-file-message-and-group-options-mean-to-the-shared-stores.md) decision 1.4). `ann@example.com` logs in with the
user name `ann@example.com` (`curl -u ann@example.com:secret imap://127.0.0.1:1143/`). With a
mail domain set, mail to an address at another domain is refused `550 5.7.1 Relaying denied`.
Because `docs` has a `--share-access`, it is closed to everyone not named, anonymous callers
included.

The options are `--mail-domain`, `--mailbox`, `--mailbox-file` (a CSV of mailboxes),
`--mail-alias`, `--mail-catch-all` and `--shared-folder` for mail; `--share`,
`--share-access` and `--bucket` for files; `--topic`, `--queue`, `--topic-map` and
`--topic-access` for messages; and `--group` for sets of accounts. Each repeats, and each
argument is one item whose parts are separated by `;`, percent-encoded where they must hold
a `;` or the separator. A key or flag it does not know is refused, never ignored, and
`--mail-catch-all` and `@everyone` grants warn at every start because they widen access.
`surl --aihelp mail`, `surl --aihelp messages`, `surl --aihelp content` and
`surl --aihelp auth` list every option with its keys and exit codes. The terms (message bus,
canonical topic, share, share access, mail domain, mail alias, catch-all, shared folder,
account group, config file) are in the [glossary](Documentation/Wiki/Glossary.md). Seeding,
resetting and snapshotting these stores from a test is the subject of
[Surl as a stand-in for tests](Documentation/Wiki/Surl-As-A-Stand-In.md).

## Logging

Surl logs at one of five levels, as curl does
([ADR-0033](Documentation/Planning/Decisions/ADR-0033-console-log-levels-trace-dumps-and-the-log-file.md)):

| Level | Selected by | What it writes |
| --- | --- | --- |
| `none` | `-s` | nothing, not even the `Listening on` lines or failure messages |
| `error` | `-s -S` | the `surl: (N)` failure messages, and a protocol server's failures |
| `info` | the default | the `Listening on` lines, the startup warnings, one line per exchange |
| `verbose` | `-v` | a line for every exchange event: bytes received, bytes sent, notes |
| `trace` | `--trace <file>`, `--trace-ascii <file>` | a dump of every byte to `<file>`, `-` for stdout |

`--log-level <level>` picks a level by name, and the last level option given wins.
`--trace-time` stamps each exchange log line with the time. The log goes to stderr, or is appended
to the file `--log-file <file>` names; failure messages always go to stderr.

```
surl -v --trace-time --directory site http://127.0.0.1:8080/
surl --trace-ascii - --directory site http://127.0.0.1:8080/
surl --log-file surl.log --directory site http://127.0.0.1:8080/
```

`surl --help` lists the common options and the help categories, `surl --help all` every
option, `surl --help <category>` one category (`surl --help logging`), and
`surl --help <option>` one option (`surl --help --user`). `surl --manual` holds the longer
text: a deployment checklist, the data directory, accounts, log levels, limits and exit
codes.

## Help for AI agents

An AI agent learning to call surl should read `surl --aihelp` first: Markdown on stdout,
exit 0, generated from the same option table and help categories as `surl --help`, so the
two cannot drift. It has no upstream curl equivalent
([ADR-0046](Documentation/Planning/Decisions/ADR-0046-surl-aihelp-markdown-help-for-ai-agents.md)).

```
surl --aihelp
surl --aihelp listen-urls
surl --aihelp http
surl --aihelp exit-codes
surl --aihelp all
```

The first writes the overview - what surl is, how a command line is built, and the topic
list. `surl --aihelp <topic>` writes one topic: every help category is a topic, plus
`control`, `exit-codes`, `extended` and `listen-urls`; the overview lists them all. Each topic page has the same five sections - About,
Schemes, Options (argument type, default, allowed values, whether it loosens security),
Exit codes (with what to do next) and Examples (exact command lines and what surl prints).
`surl --aihelp all` writes the overview and every topic in one document; an unknown topic
gets the topic list.

## Using Surl from a test suite or an AI agent

`surl` is one of three hosts of the same servers (ADR-0098, ADR-0099, ADR-0103). Each keeps
`surl`'s secure-by-default rules: nothing is looser than `surl` with the same options.

**From a .NET test suite: `Surl.Api`.** It starts a server in process, with no `surl` process,
on port 0 so a free port is taken, and several instances run side by side. This is
`Application/Surl.Api/README.md`'s example:

```csharp
using Surl.Api;

var options = new SurlServerOptions { ListenUrls = { "http://127.0.0.1:0" } };
options.Files["hello.txt"] = "hello"u8.ToArray();

var server = await SurlServer.StartAsync(options);
// server.BoundUrl is http://127.0.0.1:<the bound port>/ - port 0 takes a free one;
// server.BoundUrls lists every listen URL, in order, with its bound port.
// ... run the client against server.BoundUrl ...
var exitCode = await server.StopAsync();   // SurlExitCode.Ok
```

Most properties are spellings of a `surl` option; the rest (`RecordExchanges` and its bounds
`MaxRecorded*`, `HookTimeLimit`, `Files`, `Log`, `ProtocolServers`, `Stores`, `AreExtensionsTurnedOn`, `TimeProvider`, the
start-time seeds) configure the host and the test, not the command line. A start `surl` would
refuse throws `SurlServerStartException`. With `RecordExchanges` set, `server.Exchanges` holds each exchange's
bytes, its listen URL and its scheme. The [package's README](Application/Surl.Api/README.md) covers
the rest: queries and waits, fault rules, hooks, seeding, reset and snapshots, and a test's own
protocol server. The NuGet package `Surly.Surl.Api` is on nuget.org from 0.1.12
(`dotnet add package Surly.Surl.Api --prerelease`), and each GitHub release from `v0.1.10` carries it as a
`.nupkg` file too (see [Download](#download)).

**From an AI agent: `Surl.Mcp`.** `surl-mcp` is an MCP server on standard input and output. An MCP
client starts it as a stdio server, for example with the `surl-mcp` binary from a release
archive, which needs no .NET runtime. It is also packed as the NuGet package `Surly.Surl.Mcp`,
a .NET tool of type `McpServer` that is on nuget.org from 0.1.12: install it with
`dotnet tool install -g Surly.Surl.Mcp --prerelease` and start `surl-mcp`, or run it with
`dnx Surly.Surl.Mcp --prerelease`. Each GitHub release from `v0.1.10` carries it as a `.nupkg` file too. It
registers these tools:

| To | Tools |
| --- | --- |
| Run servers | `start_server`, `list_servers`, `stop_server` |
| Watch what happens | `get_exchanges`, `get_events`, `wait_for_event` |
| Change the stores | `seed_mail`, `put_file`, `delete_file`, `set_file_read_only`, `publish_message`, `set_key`, `add_ldap_entries`, `add_dns_zone` |
| Any store, by its own operations | `list_store_operations`, `run_store_operation` |
| Read the stores back | `list_mailboxes`, `list_messages`, `read_message`, `read_file`, `list_files`, `browse_queue`, `read_retained_message`, `read_log`, `read_key`, `list_keys`, `read_directory`, `read_zone` |
| Manage accounts | `add_account`, `remove_account`, `set_account_password`, `add_proxy_account`, `remove_proxy_account`, `set_proxy_account_password`, `add_tls_srp_account`, `remove_tls_srp_account`, `set_tls_srp_account_password` |
| Reset, snapshot and restore (all stores, or the set named in `stores`) | `reset_server`, `snapshot_server`, `restore_server` |
| Inject faults | `add_fault`, `list_faults`, `remove_fault` |

A reset, snapshot or restore acts on every store unless a set is named: `stores` on these tools, an
`IReadOnlyCollection<StoreKind>` on `Surl.Api` and the `stores` query key on the control endpoint. With a data
directory the stores in memory can still be reset by naming them. See
[Choosing the stores](Documentation/Wiki/Surl-As-A-Stand-In.md#choosing-the-stores).

The `surl://aihelp` resources carry the pages of `surl --aihelp`, so the agent learns the
options from the same text. Listen URLs must be loopback unless the host was started with
`--allow-non-loopback`, and local paths are confined by `--root`. See
[`Application/Surl.Mcp/README.md`](Application/Surl.Mcp/README.md).

### Surl.Mcp on Glama

[![StewartScottRogers/Surl MCP server](https://glama.ai/mcp/servers/StewartScottRogers/Surl/badges/score.svg)](https://glama.ai/mcp/servers/StewartScottRogers/Surl)

`Surl.Mcp` is listed in the [Glama MCP server directory](https://glama.ai/mcp/servers/StewartScottRogers/Surl).
There you can browse its tools and check its quality score, and try it in the browser with
[MCP Inspector](https://glama.ai/mcp/inspector) before installing it.

## Use Surl as a stand-in in your tests

Surl is built to be run against in place of a real mail server, bucket, broker or file site in someone
else's integration tests, several protocols at once. [Surl as a stand-in for tests](Documentation/Wiki/Surl-As-A-Stand-In.md)
says how: embed it with `Surl.Api`, seed, reset and snapshot its stores, inject faults, query and wait for
events, drive it from any language through the loopback control endpoint, or from an AI agent through
`Surl.Mcp`, with one recipe test for each scenario. The same text is in [Application/Surl.Api/README.md](Application/Surl.Api/README.md).

## Extended protocols

Surl also answers the schemes [the Curl port](https://github.com/StewartScottRogers/Curl) adds and
upstream curl does not have. Each is a `Surl.Extended.Protocol.<Name>` server, composed by
`surl` and judged by its protocol's **specification**, not by upstream curl
([ADR-0083](Documentation/Planning/Decisions/ADR-0083-how-surl-serves-the-curl-ports-extended-protocols-and-how-they-are-tested.md)):

| Job | Schemes |
| --- | --- |
| Object and file stores | `s3`, `az`, `abfs`, `abfss`, `gs`, `oci` |
| HTTP-based | `grpc`, `grpcs`, `signalr`, `signalrs`, `socketio`, `socketios`, `webtransport`, `mcp`, `mcps`, `mcp+stdio`, `coap`, `coaps` |
| Lookup | `dns` |
| Messaging | `mqtt5`, `mqtt5s`, `mqtt5+ws`, `amqp`, `amqps`, `amqp1`, `amqp1s`, `kafka`, `kafkas`, `nats`, `natss`, `stomp`, `stomps`, `xmpp`, `xmpps` |
| Log collection | `syslog`, `syslogs` |
| Data store | `redis`, `rediss`, `memcached`, `memcacheds` |
| Tunnels and proxies | `masque`, `wireguard` |

`SURL_EXTENSIONS=0` turns every one of them off; such a scheme is then refused like an unknown
one (exit code 1). The Curl port's Plugin protocol is skipped: it has no wire protocol to serve.
The Curl port's client runs against these servers only in `Integration` tests and is never proof.
See the product overview, [Extended protocols](Documentation/Product/Product-Overview.md#extended-protocols).

## Upstream curl validates Surl; Surl later validates the Curl port

Surl is measured against **upstream curl** - the original C implementation at
[github.com/curl/curl](https://github.com/curl/curl), release 8.21.0 - and nothing else.
A Surl behaviour is right when a pinned upstream curl build completes the exchange
against it. Each build is pinned by path and SHA-256 in
[`UpstreamCurlBuilds.json`](UpstreamCurlBuilds.json), because a bare `curl` on a command
line can be any number of other programs.

Once Surl stands on its own, it becomes the instrument that measures
[the Curl port](https://github.com/StewartScottRogers/Curl), a C# port of curl: the port
runs the same conversations against Surl beside upstream curl, and wherever the two
disagree, upstream is right. The port is never used to validate Surl, so that check can
never come out circular. See
[ADR-0003](Documentation/Planning/Decisions/ADR-0003-upstream-curl-is-surls-only-oracle.md).

## Built by a dark factory

Surl is built the way the Curl port is: by a *dark factory* - an unattended production
line of Claude Code agents shaped for this one job, not a general-purpose coding bot.

1. **Plan.** The work is decomposed into small tasks on the [task board](Tasks/README.md),
   one Markdown file per task, each with dependencies and checkable acceptance criteria.
2. **Run.** Since 2026-12-03 the Claude Code session is the coordinator: it claims each
   ready task and hands it to one Claude Code subagent in its own git worktree. The
   limits and the integration rules are in the "Dark factory" section of
   [CLAUDE.md](CLAUDE.md). `RunDarkFactory.cmd` shifts and herdr tabs are not used; the
   script stays in the repository.
3. **Specialise.** Each run uses agents shaped for a server mate of curl, in
   `.claude/agents`: a protocol architect and implementer, a test writer, a build fixer, a
   code reviewer, a coverage auditor, and a conformance auditor that points pinned
   upstream curl at Surl and checks every exchange.
4. **Gate.** A finished task lands only if the solution builds with warnings as errors,
   which holds cyclomatic complexity to at most 10, and the fast tests pass. Every
   production library, and the `Surl.Console`, `Surl.Api` and `Surl.Mcp` hosts, is also held to 100%
   line and branch coverage and a Change Risk Anti-Patterns (CRAP) score of at most 30.
   `Measure-CodeQuality.ps1` measures those two; it is part of neither a lane's check
   before it pushes nor the CI workflow.
5. **Escalate.** Anything that needs a human decision is moved to `Blocked` with the
   question written down, and the shift ends with an alarm until someone answers it.

The lights stay off; a person sets direction and answers blocked questions.

## Download

[GitHub releases](https://github.com/StewartScottRogers/Surl/releases) carry native binaries
for Windows, Linux and macOS, on x64 and Arm64. The [**download page**](DOWNLOAD.md) lists
every file, and the command an Apple silicon Mac needs now. The one-line installers fetch `surl`
from the newest release:

```sh
curl -fsSL https://raw.githubusercontent.com/StewartScottRogers/Surl/master/install.sh | sh    # Linux, macOS
```

```powershell
irm https://raw.githubusercontent.com/StewartScottRogers/Surl/master/install.ps1 | iex          # Windows
```

A release also holds `surl-mcp-<runtime identifier>` archives, the native `surl-mcp` MCP
server, and `SHA256SUMS`. From `v0.1.10` it holds the NuGet packages `Surly.Surl.Api` and
`Surly.Surl.Mcp` as `.nupkg` files too. Both packages are on nuget.org from 0.1.12. Give
`--prerelease`, because without it `dotnet` takes 0.1.18, the newest version that is not a preview:

```
dotnet add package Surly.Surl.Api --prerelease
dotnet tool install -g Surly.Surl.Mcp --prerelease    # or run it with: dnx Surly.Surl.Mcp --prerelease
```

From `v0.1.13` the `surl` command line is on nuget.org and in each release too, as the .NET tool
`Surly.Surl.Console`. It needs the .NET 10 SDK:

```
dotnet tool install -g Surly.Surl.Console --prerelease            # installs the surl command
dotnet dnx Surly.Surl.Console --prerelease -- <options> <url>     # or runs surl without that install
```

`surl`'s arguments go after `--`. A script or a test harness should install the tool rather than
run it through `dnx`: run from `cmd.exe`, `dnx` exited 0 when `surl` exited 2 (measured on
Windows with the .NET 10.0.404 SDK). The GitHub release's native `surl` binary needs no .NET, and
you can also build `surl` from source.

## Build and test

Needs the .NET 10 SDK. Builds and tests on Windows, Linux and macOS. [Setting up a new computer](Documentation/Wiki/New-Computer.md)
goes from bare Windows to green fast tests, and `Test-ComputerSetup.ps1` reports what this computer lacks.

```
dotnet build
dotnet test --filter "TestCategory!=Integration"
```

Work the board with Claude Code: the session claims ready tasks and starts one worktree
subagent per task, as the "Dark factory" section of [CLAUDE.md](CLAUDE.md) describes.
`RunDarkFactory.cmd` shifts are retired and not used; the
[Dark factory recipes](Documentation/Wiki/Dark-Factory-Recipes.md) page records them for
history.

## Repository layout

Projects are grouped by what they do
([ADR-0079](Documentation/Planning/Decisions/ADR-0079-projects-are-grouped-in-category-folders.md)).
Each `.UnitTests` project sits beside the library it tests.

| Folder | Holds |
| --- | --- |
| `Application/` | the three hosts - `surl` (`Surl.Console`), `Surl.Api` and `surl-mcp` (`Surl.Mcp`) - the command line (`Surl.Cli`), the composition they share (`Surl.Composition`), `Surl.Mcp.UnitLibrary` and the control endpoint (`Surl.Control`) |
| `Foundation/` | the protocol contracts, the serving engine (`Surl.Core`), networking, content store, accounts, cookies, output and the compression codecs (`Surl.Compression`) |
| `Cryptography/` | the hand-built primitives (ChaCha20, Curve25519, Ed25519, Poly1305 and others), TLS 1.3 (the handshake for QUIC, and a server stream for where `SslStream` cannot serve the client), DTLS 1.2, TLS-SRP, and Kerberos with its loopback test KDC |
| `Protocols/DataStore/` | the extended Redis and memcached servers |
| `Protocols/FileTransfer/` | FTP, SSH (SCP and SFTP), TFTP and SMB |
| `Protocols/Http/` | HTTP, the HTTP and HTTPS proxy, WebSocket and RTSP, with HTTP/2, HTTP/3, QUIC, HPACK and QPACK, and the HTTP message, HTTP serving, WebSocket and MCP serving libraries |
| `Protocols/Mail/` | SMTP, IMAP and POP3, the mail store they share, and the line machinery (`Surl.LineProtocol`) they share with the HTTP and SOCKS proxies |
| `Protocols/Messaging/` | LDAP and MQTT, and the shared message bus |
| `Protocols/Lookup/`, `Protocols/Terminal/` | DICT and Gopher, and TELNET |
| `Protocols/Proxy/` | the SOCKS4, SOCKS4a, SOCKS5 and SOCKS5h proxy server (the HTTP proxy is in `Protocols/Http/`) |
| `Conformance/` | `Surl.Conformance.UnitLibrary` (locating and running the pinned upstream curl builds; parsing, selecting and verifying upstream curl's own test cases; running the pinned Curl port client and comparing the port with upstream curl) and `Surl.Conformance.UnitTests` (its unit tests; the tests that run pinned upstream curl against a live `surl`; the imported upstream test cases and the run that composes the protocol libraries' server halves to play them; the Curl port runs; and the stand-in recipe tests) |

An extended protocol server is named `Surl.Extended.Protocol.<Name>`. It sits in the folder
for its job beside the original servers.

## Read more

- [Download and install](DOWNLOAD.md) - every supported platform, release files, installers and checksums
- [Product overview](Documentation/Product/Product-Overview.md) - scope, architecture, phases and the oracle
- [Task board](Tasks/README.md) - what is being worked on, one Markdown file per task
- [Decisions](Documentation/Planning/Decisions/README.md) - every architecture decision record

## Licence

See [LICENSE.txt](LICENSE.txt).
