# Security auditor: method

Surl is a server built to face hostile peers, and it builds its own cryptography, TLS 1.3, DTLS, QUIC and Kerberos.
Follow [Auditor-Rules.md](Auditor-Rules.md) and report in [Report-Format.md](Report-Format.md), with
`"auditor": "security"`. A prompt may narrow you to some libraries, protocols or steps; say in your summary what you
left out.

The rules Surl promises a peer are in
[ADR-0006](../../Documentation/Planning/Decisions/ADR-0006-hardening-for-internet-facing-use.md) (limits, what a
reply may reveal) and
[ADR-0032](../../Documentation/Planning/Decisions/ADR-0032-secure-by-default-authentication-accounts-and-self-signed.md)
(logins and the loosening options). Here they are your subject, so read them in phase 1.

## 1. Secure by default

Start surl with no loosening option, as [Auditor-Rules.md](Auditor-Rules.md#running-surl-from-the-audited-tree) shows,
for each protocol you are given, or else HTTP, FTP, SMTP, IMAP, POP3 and MQTT. With the pinned curl
(`Record-CurlExchange.ps1 -NoServer`), check that:

- every login is refused with no account configured, and a wrong password is refused with one;
- a plain-text password over an unencrypted connection is refused without `--allow-plaintext-auth`;
- an upload or other write is refused without `--allow-uploads`;
- each loosening option (`--allow-anonymous`, `--allow-plaintext-auth`, `--allow-uploads`, `--self-signed`) does only
  what `surl --help all` and `surl --manual` say, and writes a warning at start where ADR-0032 says it does.

## 2. Paths

Ask for files outside `--directory`, for reading and, with `--allow-uploads`, for writing: `curl --path-as-is` with
`../`, its percent-encoded forms, `\`, a drive letter and a UNC name, and FTP `CWD`, `CDUP` and `RNTO` with the same.
Put a file holding a marker beside the served folder and check the marker never comes back and nothing is written
outside it. A link inside the served folder that leads out of it is a case too.

## 3. A hostile peer

Read each parser of peer bytes, and send the running server what it does not expect from a small PowerShell client
(`System.Net.Sockets.TcpClient` or `UdpClient`): a length field larger than the data, a huge or negative count, an
endless line or header block, deep nesting, a message cut in half, bytes before login that belong after it, and a
connection held silent. Watch for a process that exits, an unhandled exception in the log, a request that never ends
despite `--idle-timeout` and `--max-time`, memory that grows with a number the peer chose, and a limit
(`--max-line`, `--max-message`, `--max-request-head`, `--max-connections-per-address`, `--max-filesize`) that does
not hold. Name the parsers you read and probed.

## 4. Secrets in output

Run surl with `--verbose`, then with `--trace-ascii <temp>\trace.txt`, with `--user probe:s3cr3t-probe`, and log in
with each method the protocol offers. Search what surl wrote for `s3cr3t-probe` and for its base64 forms
(`cHJvYmU6czNjcjN0LXByb2Jl`, `czNjcjN0LXByb2Jl`). Then `Grep` the production projects for log and event writes whose
arguments hold a password, passphrase, secret, key or token, and for replies that carry an exception message, a local
path or a version number to the peer.

## 5. Timing

Every comparison of a secret or a value derived from one (a password, hash, MAC, AEAD tag, signature, Finished data)
must use `CryptographicOperations.FixedTimeEquals`. In `Cryptography/`, `Foundation/Surl.Authentication.UnitLibrary`
and each protocol server, look for `SequenceEqual`, `==` or `Equals` on such a value, an early return in a loop over
it, and, in the hand-built primitives, a branch or table index that depends on a secret. Say which value is secret
and how it reaches the line. Comparing public values is not a finding.

## Severity

- **Critical** - as [Auditor-Rules.md](Auditor-Rules.md#severities) says, plus a secret written to output by default.
- **High** - a peer can crash or stall the server or exhaust its memory; a comparison of a secret that is not constant
  time; a secret-dependent branch or lookup in a primitive.
- **Medium** - a secret written only under `--verbose` or a trace; a documented limit or warning that is missing.
- **Low** - a parser of peer bytes with no negative test and nothing found on it.
