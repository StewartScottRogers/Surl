# ADR-0051 — The SSH transport, host keys and user authentication surl offers upstream curl

- **Status:** Accepted
- **Date:** 2026-09-29
- **Decided by:** Claude under Stewart's delegation (root `CLAUDE.md`, "Decisions"), 2026-09-29,
  in BL-154 (FR-039, FR-040).
- **Amends:** [ADR-0002](ADR-0002-mirror-the-curl-ports-project-map.md) decision 3's table:
  `Surl.Cryptography.Rc4` and `Surl.Cryptography.BcryptPbkdf` join it (decision 3 below), each
  referencing nothing, as [ADR-0048](ADR-0048-the-hand-built-ssh-primitive-libraries.md)'s four
  primitive libraries do. [ADR-0032](ADR-0032-secure-by-default-authentication-accounts-and-self-signed.md)
  section 9's warnings grow by two lines (decision 11). `IAuthenticationPolicy` (ADR-0032 section 6,
  amended by [ADR-0038](ADR-0038-checked-logins-carry-the-login-note-and-the-server-writes-it.md))
  is unchanged; SSH logins get a new interface beside it (decision 7).
- **Amended by:** [ADR-0058](ADR-0058-the-ssh-key-exchange-and-host-key-reading-choices-adr-0051-left-open.md),
  the key exchange and host-key reading choices BL-160 made where decisions 2.1, 4 and 9 are silent;
  [ADR-0060](ADR-0060-messages-before-the-clients-kexinit-in-a-server-started-ssh-re-exchange.md),
  which replaces decision 2.2's fifth choice (BL-237);
  [ADR-0061](ADR-0061-blowfish-cast-128-and-ripemd-160-for-curls-openssl-builds.md), which adds
  `blowfish-cbc`, `cast128-cbc`, `hmac-ripemd160` and `hmac-ripemd160@openssh.com` from curl's
  OpenSSL builds to decision 2's weak table (BL-252); Amendment 1 below, the choices BL-171
  made composing the SSH server in `Surl.Console`; and Amendment 2 below, the choices BL-222 made
  serving host certificates.

## Context

`surl scp://...` and `surl sftp://...` are to be the server upstream curl's `scp://` and
`sftp://` transfers talk to. Every pinned build carries libssh2/1.11.1
(`UpstreamCurlBuilds.json`). SSH is a binary protocol that encrypts before it authenticates, so a
canned server can record what curl sends in clear - its identification line and its
`SSH_MSG_KEXINIT` (RFC 4253 sections 4.2 and 7.1) - and nothing after. This ADR decides, from that
measurement, the transport `Surl.Protocol.Ssh` offers, where its host keys come from, how users
log in and the contract they log in through, the limits, the log notes and the help category, so
BL-156 to BL-172 are built without a question. How SCP and SFTP requests are answered is BL-155's
ADR.

### What upstream curl 8.21.0 sends (measured)

- **Build:** the Windows reference build, `C:\Program Files\Git\mingw64\bin\curl.exe`, SHA-256
  `0E773709C3A44DB47B88B71351D902027682ED87C3BD3821009E454BACCA8778`, `curl 8.21.0
  (x86_64-w64-mingw32) libcurl/8.21.0 Schannel ... libssh2/1.11.1`, on 2026-09-29.
- **Tool:** `Record-CurlExchange.ps1 -Port 47301 -Raw -RawReplyFirst -RawReply 'SSH-2.0-surl\r\n'
  -CurlArgs <args>`: the recorder sends `SSH-2.0-surl` CR LF at once and records what curl sends
  until it goes quiet, then hangs up.
- **Runs** (`<P>` is `127.0.0.1:47301`):

  | Case | `CurlArgs` | Exit | What curl did |
  | --- | --- | --- | --- |
  | A | `-sS -v sftp://<P>/x` | 2 | nothing on the wire: `curl: Could not find a known_hosts file`, `curl: (2) Failed initialization` |
  | B | `-sS -v scp://<P>/x` | 2 | the same as A |
  | C | `-sS -v sftp://<P>/x --compressed-ssh` | 2 | the same as A |
  | D | `-sS -v sftp://<P>/x -k` | 2 | identification and `KEXINIT`, then `(2) Failure establishing ssh session: -1, Unable to exchange encryption keys` when the recorder hung up |
  | E | `-sS -v scp://<P>/x -k` | 2 | the same as D |
  | F | `-sS -v sftp://<P>/x -k --compressed-ssh` | 2 | the same as D, with the compression lists below |
  | G | `-sS -v sftp://<P>/x --hostpubsha256 47DEQpj8HBSa+/TImW+5JCeuQeRkm5NMpJWZG3hSuFU=` | 2 | the same as D: no `known_hosts` file is needed |
  | H | `-sS -v sftp://<P>/x --knownhosts <an empty file>` | 2 | `* SSH: did not find host '127.0.0.1' in '<file>'`, then the same as D |
  | I | `-sS -v sftp://<P>/x -k -u user:secret` | 2 | the same as D; `* SSH: user 'user'` (without `-u`: `* SSH: user ''`) |

  Runs D to I also note `* SSH: libssh2 cryptography backend: WinCNG`. Every run's bytes are
  the same except the 16-byte cookie and the random padding: D, E, G, H and I byte for byte, F
  in its compression lists (checked by comparing the recordings outside those fields).

- **Identification line:** `SSH-2.0-libssh2_1.11.1` CR LF, sent after the server's.
- **Run D, 1112 bytes** (identification line, then one unencrypted packet: `packet_length`
  `0x0000043C`, `padding_length` 11, message 20 `SSH_MSG_KEXINIT`, cookie, ten name-lists,
  `first_kex_packet_follows` 0, reserved 0, padding):

  ```
  5353482D322E302D6C6962737368325F312E31312E310D0A0000043C0B14BE006AA04B6206A80970B74D2640F06E0000
  01006469666669652D68656C6C6D616E2D67726F75702D65786368616E67652D7368613235362C6469666669652D6865
  6C6C6D616E2D67726F757031362D7368613531322C6469666669652D68656C6C6D616E2D67726F757031382D73686135
  31322C6469666669652D68656C6C6D616E2D67726F757031342D7368613235362C6469666669652D68656C6C6D616E2D
  67726F757031342D736861312C6469666669652D68656C6C6D616E2D67726F7570312D736861312C6469666669652D68
  656C6C6D616E2D67726F75702D65786368616E67652D736861312C6578742D696E666F2D632C6B65782D737472696374
  2D632D763030406F70656E7373682E636F6D000000827273612D736861322D3531322C7273612D736861322D3235362C
  7273612D736861322D3531322D636572742D763031406F70656E7373682E636F6D2C7273612D736861322D3235362D63
  6572742D763031406F70656E7373682E636F6D2C7373682D7273612C7373682D7273612D636572742D763031406F7065
  6E7373682E636F6D0000009763686163686132302D706F6C7931333035406F70656E7373682E636F6D2C616573323536
  2D6374722C6165733139322D6374722C6165733132382D6374722C6165733235362D6362632C72696A6E6461656C2D63
  6263406C797361746F722E6C69752E73652C6165733139322D6362632C6165733132382D6362632C617263666F757231
  32382C617263666F75722C336465732D6362630000009763686163686132302D706F6C7931333035406F70656E737368
  2E636F6D2C6165733235362D6374722C6165733139322D6374722C6165733132382D6374722C6165733235362D636263
  2C72696A6E6461656C2D636263406C797361746F722E6C69752E73652C6165733139322D6362632C6165733132382D63
  62632C617263666F75723132382C617263666F75722C336465732D6362630000009D686D61632D736861322D3235362C
  686D61632D736861322D3235362D65746D406F70656E7373682E636F6D2C686D61632D736861322D3531322C686D6163
  2D736861322D3531322D65746D406F70656E7373682E636F6D2C686D61632D736861312C686D61632D736861312D6574
  6D406F70656E7373682E636F6D2C686D61632D736861312D39362C686D61632D6D64352C686D61632D6D64352D393600
  00009D686D61632D736861322D3235362C686D61632D736861322D3235362D65746D406F70656E7373682E636F6D2C68
  6D61632D736861322D3531322C686D61632D736861322D3531322D65746D406F70656E7373682E636F6D2C686D61632D
  736861312C686D61632D736861312D65746D406F70656E7373682E636F6D2C686D61632D736861312D39362C686D6163
  2D6D64352C686D61632D6D64352D3936000000046E6F6E65000000046E6F6E650000000000000000000000000026B11F
  A0183A78EF01D0F3
  ```

- **Run F, 1152 bytes** (`packet_length` `0x00000464`, `padding_length` 7):

  ```
  5353482D322E302D6C6962737368325F312E31312E310D0A000004640714A34A9E729FCF919768A8EE2A29147DA00000
  01006469666669652D68656C6C6D616E2D67726F75702D65786368616E67652D7368613235362C6469666669652D6865
  6C6C6D616E2D67726F757031362D7368613531322C6469666669652D68656C6C6D616E2D67726F757031382D73686135
  31322C6469666669652D68656C6C6D616E2D67726F757031342D7368613235362C6469666669652D68656C6C6D616E2D
  67726F757031342D736861312C6469666669652D68656C6C6D616E2D67726F7570312D736861312C6469666669652D68
  656C6C6D616E2D67726F75702D65786368616E67652D736861312C6578742D696E666F2D632C6B65782D737472696374
  2D632D763030406F70656E7373682E636F6D000000827273612D736861322D3531322C7273612D736861322D3235362C
  7273612D736861322D3531322D636572742D763031406F70656E7373682E636F6D2C7273612D736861322D3235362D63
  6572742D763031406F70656E7373682E636F6D2C7373682D7273612C7373682D7273612D636572742D763031406F7065
  6E7373682E636F6D0000009763686163686132302D706F6C7931333035406F70656E7373682E636F6D2C616573323536
  2D6374722C6165733139322D6374722C6165733132382D6374722C6165733235362D6362632C72696A6E6461656C2D63
  6263406C797361746F722E6C69752E73652C6165733139322D6362632C6165733132382D6362632C617263666F757231
  32382C617263666F75722C336465732D6362630000009763686163686132302D706F6C7931333035406F70656E737368
  2E636F6D2C6165733235362D6374722C6165733139322D6374722C6165733132382D6374722C6165733235362D636263
  2C72696A6E6461656C2D636263406C797361746F722E6C69752E73652C6165733139322D6362632C6165733132382D63
  62632C617263666F75723132382C617263666F75722C336465732D6362630000009D686D61632D736861322D3235362C
  686D61632D736861322D3235362D65746D406F70656E7373682E636F6D2C686D61632D736861322D3531322C686D6163
  2D736861322D3531322D65746D406F70656E7373682E636F6D2C686D61632D736861312C686D61632D736861312D6574
  6D406F70656E7373682E636F6D2C686D61632D736861312D39362C686D61632D6D64352C686D61632D6D64352D393600
  00009D686D61632D736861322D3235362C686D61632D736861322D3235362D65746D406F70656E7373682E636F6D2C68
  6D61632D736861322D3531322C686D61632D736861322D3531322D65746D406F70656E7373682E636F6D2C686D61632D
  736861312C686D61632D736861312D65746D406F70656E7373682E636F6D2C686D61632D736861312D39362C686D6163
  2D6D64352C686D61632D6D64352D39360000001A7A6C69622C7A6C6962406F70656E7373682E636F6D2C6E6F6E650000
  001A7A6C69622C7A6C6962406F70656E7373682E636F6D2C6E6F6E650000000000000000000000000035986F0AEF890A
  ```

- **The decoded name-lists**, the same both ways (client to server and server to client):

  | List | Upstream curl 8.21.0, Windows reference build (WinCNG), in curl's order |
  | --- | --- |
  | `kex_algorithms` | `diffie-hellman-group-exchange-sha256`, `diffie-hellman-group16-sha512`, `diffie-hellman-group18-sha512`, `diffie-hellman-group14-sha256`, `diffie-hellman-group14-sha1`, `diffie-hellman-group1-sha1`, `diffie-hellman-group-exchange-sha1`, `ext-info-c`, `kex-strict-c-v00@openssh.com` |
  | `server_host_key_algorithms` | `rsa-sha2-512`, `rsa-sha2-256`, `rsa-sha2-512-cert-v01@openssh.com`, `rsa-sha2-256-cert-v01@openssh.com`, `ssh-rsa`, `ssh-rsa-cert-v01@openssh.com` |
  | `encryption_algorithms` | `chacha20-poly1305@openssh.com`, `aes256-ctr`, `aes192-ctr`, `aes128-ctr`, `aes256-cbc`, `rijndael-cbc@lysator.liu.se`, `aes192-cbc`, `aes128-cbc`, `arcfour128`, `arcfour`, `3des-cbc` |
  | `mac_algorithms` | `hmac-sha2-256`, `hmac-sha2-256-etm@openssh.com`, `hmac-sha2-512`, `hmac-sha2-512-etm@openssh.com`, `hmac-sha1`, `hmac-sha1-etm@openssh.com`, `hmac-sha1-96`, `hmac-md5`, `hmac-md5-96` |
  | `compression_algorithms` | `none`; with `--compressed-ssh`: `zlib`, `zlib@openssh.com`, `none` |
  | `languages` | empty |

  The WinCNG backend offers no elliptic-curve key exchange, no `ssh-ed25519` or `ecdsa-*` host
  key and no AES-GCM. The Linux and macOS reference builds use libssh2's OpenSSL backend and are
  expected to offer more (`curve25519-sha256`, `ecdh-sha2-nistp*`, `ssh-ed25519`, `ecdsa-sha2-*`,
  `aes*-gcm@openssh.com`); they run only on CI, so **BL-172 records their lists** from the same
  command lines, and any name in them that no row of decision 2 covers gets a task filed then.

- **The Linux and macOS builds' lists (OpenSSL).** Recorded from BL-172's measurement
  (2026-09-30). A lane cannot run CI, so BL-172 recorded them with `Record-CurlExchange.ps1 -Raw
  -RawReplyFirst -RawReply 'SSH-2.0-surl\r\n' -Curl
  C:\UpstreamCurl\static-curl-8.21.0-windows-x86_64\curl.exe`: the supplementary Windows build
  `589C8E4D297B4831C82ADF0261FC1CA57CE59D663B91B4106D2EE7DFF3972648`, stunnel/static-curl's build
  of the same tag with the same libssh2 1.11.1 and OpenSSL 4.0.1 as the Linux and macOS
  reference pins (`UpstreamCurlBuilds.json`). It was used only as a predictor, never as evidence
  against the reference build (ADR-0017); `UpstreamCurlOffersSshAlgorithmsTests.KexInit_LinuxAndMacOSBuilds_ListTheOpenSslAlgorithms`
  pins these lists on the Linux and macOS CI legs, so the first CI run confirms them or fails
  with the lists it recorded. Identification `SSH-2.0-libssh2_1.11.1`; each list the same both
  ways where the message has two:

  | List | Upstream curl 8.21.0 with libssh2's OpenSSL backend, in curl's order |
  | --- | --- |
  | `kex_algorithms` | `curve25519-sha256`, `curve25519-sha256@libssh.org`, `ecdh-sha2-nistp256`, `ecdh-sha2-nistp384`, `ecdh-sha2-nistp521`, then the whole Windows list above (`diffie-hellman-group-exchange-sha256` ... `kex-strict-c-v00@openssh.com`) |
  | `server_host_key_algorithms` | `ecdsa-sha2-nistp256`, `ecdsa-sha2-nistp384`, `ecdsa-sha2-nistp521`, `ecdsa-sha2-nistp256-cert-v01@openssh.com`, `ecdsa-sha2-nistp384-cert-v01@openssh.com`, `ecdsa-sha2-nistp521-cert-v01@openssh.com`, `ssh-ed25519`, `ssh-ed25519-cert-v01@openssh.com`, then the whole Windows list above (`rsa-sha2-512` ... `ssh-rsa-cert-v01@openssh.com`) |
  | `encryption_algorithms` | `chacha20-poly1305@openssh.com`, `aes256-gcm@openssh.com`, `aes128-gcm@openssh.com`, `aes256-ctr`, `aes192-ctr`, `aes128-ctr`, `aes256-cbc`, `rijndael-cbc@lysator.liu.se`, `aes192-cbc`, `aes128-cbc`, `blowfish-cbc`, `arcfour128`, `arcfour`, `cast128-cbc`, `3des-cbc` |
  | `mac_algorithms` | the whole Windows list above, then `hmac-ripemd160`, `hmac-ripemd160@openssh.com` |
  | `compression_algorithms` | `none`; with `--compressed-ssh`: `zlib`, `zlib@openssh.com`, `none` |
  | `languages` | empty |

  Four of these names are in no row of decision 2 as first written: `blowfish-cbc`,
  `cast128-cbc`, `hmac-ripemd160` and `hmac-ripemd160@openssh.com`. BL-172 filed BL-252 for
  them, which [ADR-0061](ADR-0061-blowfish-cast-128-and-ripemd-160-for-curls-openssl-builds.md)
  decides.

### What curl does with the host key and the login (documented)

- **The host-key check.** Measured above, the pinned build refuses to start an `scp://` or
  `sftp://` transfer at all, exit 2, when it finds no `known_hosts` file and neither `-k` nor
  `--hostpubsha256`/`--hostpubmd5` is given; `--knownhosts <file>` names another file. curl's
  manual (https://curl.se/docs/manpage.html, read 2026-09-29, which documents curl 8.23.0):
  `--hostpubsha256` "Pass a string containing a Base64-encoded SHA256 hash of the remote host's
  public key. curl refuses the connection with the host unless the hashes match"; `--hostpubmd5`
  "Pass a string containing 32 hexadecimal digits ... the 128 bit MD5 checksum of the remote
  host's public key". curl's `lib/vssh/libssh2.c` at tag `curl-8_21_0` compares the SHA-256
  value up to its first `=` on both sides (so padding is optional), the MD5 value
  case-insensitively, and fails either with `CURLE_PEER_FAILED_VERIFICATION` (60), "Denied
  establishing ssh session: mismatch SHA256 fingerprint". What the pinned build does with a key
  that is missing from, or differs from, its `known_hosts` file happens after the key exchange,
  which no canned server reaches: **BL-172 measures it against surl**.
- **The host-key check, measured against surl.** Recorded from BL-172's measurement, with the
  Windows reference build (`0E773709...`, WinCNG) against a live `surl sftp://` on 2026-09-30,
  pinned in `Surl.Conformance.UnitTests`' `UpstreamCurlLogsInToSurlOverSshTests`:
  - a `--hostpubsha256` that is not surl's key's is exit 60, stderr starting `curl: (60) Denied
    establishing ssh session: mismatch SHA256 fingerprint. Remote <surl's base64> is not equal to
    <pinned>`, followed by curl's sslcerts help text;
  - `--knownhosts` naming an empty file (surl's key missing) is exit 60, and naming a file that
    holds another key for `[127.0.0.1]:<port>` is exit 60 too;
  - no pin and no `known_hosts` file is exit 2, as runs A to C above;
  - `--hostpubmd5` with surl's MD5 value, and `-k`, both complete the transfer.
- **User authentication** (`lib/vssh/libssh2.c` at `curl-8_21_0`, and libcurl's
  `CURLOPT_SSH_AUTH_TYPES`, default any): curl asks for the method list with a `none` request
  (`libssh2_userauth_list`), then tries, each only when the list names it: `publickey` (with
  `--key`/`--pubkey`, else `$HOME/.ssh/id_rsa`, then `id_dsa`, then the same names in the current
  directory), `password`, `hostbased`, the SSH agent (`publickey` again), and
  `keyboard-interactive` (answering every prompt with the password). When none succeeds it fails
  with `CURLE_LOGIN_DENIED` (67). This ADR first gave the text as "Authentication failure", a
  guess the measurement replaced: recorded from BL-172's measurement, a refused login with the
  Windows reference build writes stderr `curl: (67) Login denied`, over `scp://` and `sftp://`
  alike (`UpstreamCurlLogsInToSurlOverSshTests.Login_WrongPassword_Exits67LoginDenied`). A `none`
  request answered `SSH_MSG_USERAUTH_SUCCESS` ends authentication there (libssh2's
  `userauth_list` then reports the session authenticated).
- **Logins, measured against surl.** Recorded from BL-172's measurement: `-u tester:secret`
  logs in with `password`, and `--key`/`--pubkey` with an RSA key pair (the private key PKCS #1
  PEM, which WinCNG libssh2 reads) logs in with `publickey` naming an `ssh-rsa` key (surl's note
  `SSH login request: publickey for tester, key ssh-rsa SHA-256 ...`), each over both schemes.

## Decision

### 1. The identification string

surl sends `SSH-2.0-surl` CR LF as soon as a connection is accepted, before reading anything, and
sends no other line before it: no version number (ADR-0006 section 3) and no comment (RFC 4253
section 4.2). The client's line must start `SSH-2.0-` (or `SSH-1.99-`, which RFC 4253 section 5.1
lets a server treat as 2.0), end at CR LF or a bare LF (older clients send LF; the line hashed into
H is the one without its ending), be at most 255 bytes with its ending and hold no NUL; the client
may send nothing before it. Anything else is answered with decision 9's `DISCONNECT` 8.

### 2. The algorithms, in server order, and who builds each

The server's `KEXINIT` offers each list below in this order. RFC 4253 section 7.1 makes curl's
own order decide (the first client algorithm the server also offers), so against the Windows
reference build the negotiation is `diffie-hellman-group-exchange-sha256`, `rsa-sha2-512`,
`chacha20-poly1305@openssh.com` (no MAC), and `none` or, with `--compressed-ssh`, `zlib`. The
server order says what surl prefers and is what a client that follows the server would get.

**What was negotiated.** Recorded from BL-172's measurement (2026-09-30), read from surl's
`SSH negotiated` note (decision 10) in `UpstreamCurlLogsInToSurlOverSshTests`; it records, and
decides nothing:

- **Windows reference build (WinCNG), RSA host key** (`--throwaway-hostkey`'s 3072 bits, or a
  2048-bit `--hostkey`): measured as predicted above - kex `diffie-hellman-group-exchange-sha256`,
  host key `rsa-sha2-512`, cipher `chacha20-poly1305@openssh.com` both ways, MAC `implicit`,
  compression `none` (`zlib` both ways with `--compressed-ssh`), strict kex on.
- **Windows reference build, only an ECDSA P-256 or only an Ed25519 host key:** no common
  host-key algorithm, since WinCNG lists only RSA ones. curl exits 2, `curl: (2) Failure
  establishing ssh session: -5, Unable to exchange encryption keys`, and surl notes `SSH no common
  host key algorithm; client offered rsa-sha2-512,...`
  (`HostKey_OnlyEllipticCurveOnTheWindowsBuild_Exits2NoCommonHostKeyAlgorithm`).
- **Linux and macOS reference builds (OpenSSL):** measured by the `CI` run
  https://github.com/StewartScottRogers/Surl/actions/runs/43906686682 (attempt 1 of the
  `ubuntu-latest` and `macos-latest` legs, `linux-x64` and `osx-arm64`; no test failed; recorded in
  `Documentation/Conformance/Conformance-Off-Windows.md`). On both platforms surl's `SSH negotiated`
  line read kex `curve25519-sha256`, cipher `chacha20-poly1305@openssh.com` both ways, MAC
  `implicit` both ways, compression `none` both ways, strict kex on; the host key was `rsa-sha2-512`
  for the RSA key (`rsa-sha2-256` where the test pinned a different key in `known_hosts`) and
  `ssh-ed25519` for an Ed25519 key. The ECDSA-only and Ed25519-only transfers
  (`HostKey_OnlyEllipticCurveOnOpenSslBuilds_NegotiatesItAndDownloadsTheFile`, `"ecdsa-sha2-nistp256"`
  and `"ssh-ed25519"`) passed on both platforms, and the test asserts `host key <type>,` in that
  line, so `ecdsa-sha2-nistp256` was negotiated too; the record quotes no `SSH negotiated` line for
  that test, so the ECDSA line itself is that assertion rather than a quoted line. The macOS build
  also agreed `blowfish-cbc` and `cast128-cbc` with `hmac-sha2-256` when surl offered only those
  (`UpstreamCurlAgreesWeakSshAlgorithmsWithSurlTests`, passed on macOS, skipped on Linux).
  `--compressed-ssh` (`zlib`) was not measured by that run; its prediction stands from the
  `KEXINIT` list (Context).
  Two SSH tests were Inconclusive on one platform each, by the runner's own state and not by a
  result: `HostKey_NoPinAndOnlyTheAccountsOwnKnownHostsFile_Exits60` on `linux-x64` ("the account's
  own home directory holds no .ssh/known_hosts for curl to fall back to"; it passed on macOS) and
  `HostKey_NoPinAndNoKnownHostsFile_Exits2` on `osx-arm64` ("the account's own home directory holds
  .ssh/known_hosts, which curl falls back to"). No SSH test failed, so no follow-up task was filed.
- **Never negotiated by any run**, so covered by `Surl.Protocol.Ssh`'s unit tests only: the
  `curve25519-sha256@libssh.org`, `ecdh-sha2-*`, `diffie-hellman-group16-sha512`,
  `diffie-hellman-group18-sha512` and `diffie-hellman-group14-sha256` kex methods, the
  `ecdsa-sha2-nistp384`, `ecdsa-sha2-nistp521` and `rsa-sha2-256` host-key algorithms, the
  `aes*-gcm@openssh.com` and `aes*-ctr` ciphers, every `hmac-*` MAC (`chacha20-poly1305` wins on
  both backends), `zlib@openssh.com`, and every `--allow-weak-ssh-algorithms` entry.
- **One disagreement:** about one connection in 270 with the Windows build fails with `curl: (2)
  Failure establishing ssh session: -8, Unable to exchange encryption keys` after surl has noted
  the agreed algorithms (`diffie-hellman-group-exchange-sha256`), with no further note. BL-172 did
  not hide it with a retry; BL-251 is its fix in `Surl.Protocol.Ssh`.

**Offered by default:**

| List | Server order | Built by |
| --- | --- | --- |
| kex | `curve25519-sha256`, `curve25519-sha256@libssh.org` | BL-167 (ADR-0048's `Surl.Cryptography.Curve25519`) |
| | `ecdh-sha2-nistp256`, `ecdh-sha2-nistp384`, `ecdh-sha2-nistp521` | BL-160 (`ECDiffieHellman`) |
| | `diffie-hellman-group-exchange-sha256`, `diffie-hellman-group16-sha512`, `diffie-hellman-group18-sha512`, `diffie-hellman-group14-sha256` | BL-160 (`BigInteger.ModPow`, RFC 3526 primes) |
| | `kex-strict-s-v00@openssh.com` (a pseudo-algorithm, last; decision 2.1) | BL-159, BL-160 |
| host key | `ssh-ed25519` | BL-168 (`Surl.Cryptography.Ed25519`) |
| | `ecdsa-sha2-nistp256`, `ecdsa-sha2-nistp384`, `ecdsa-sha2-nistp521` | BL-160 (`ECDsa`) |
| | `rsa-sha2-512`, `rsa-sha2-256` | BL-160 (`RSA`, RFC 8332) |
| | each `<name>-cert-v01@openssh.com` for a key `--hostcert` certifies, before its plain name | BL-222 |
| cipher | `chacha20-poly1305@openssh.com` | BL-169 (`Surl.Cryptography.ChaCha20`, `.Poly1305`) |
| | `aes256-gcm@openssh.com`, `aes128-gcm@openssh.com`, only where `AesGcm.IsSupported` | BL-161 |
| | `aes256-ctr`, `aes192-ctr`, `aes128-ctr` | BL-161 (`Aes.EncryptEcb`) |
| MAC | `hmac-sha2-256-etm@openssh.com`, `hmac-sha2-512-etm@openssh.com`, `hmac-sha2-256`, `hmac-sha2-512` | BL-161 |
| compression | `none`, `zlib@openssh.com`, `zlib` | BL-170 (`ZLibStream`) |

- **Host-key algorithms are offered only for the keys surl holds** (decision 4): an RSA key gives
  `rsa-sha2-512,rsa-sha2-256`, an ECDSA key its curve's name, an Ed25519 key `ssh-ed25519`. A
  kex method that needs a signature is offered only when a host key is held, which is always
  (decision 4 refuses a start without one).
- **`diffie-hellman-group-exchange-sha256`** (RFC 4419): the server answers the client's
  `min`/`n`/`max` with the smallest RFC 3526 group (2048, 3072, 4096, 6144 or 8192 bits) of at
  least `n` bits within `[min, max]`, else the largest within it; none within it (or `min` above
  8192, `max` below 2048) is `DISCONNECT` 3.
- **`first_kex_packet_follows`** set by a client whose guess is wrong: the guessed packet is
  discarded (RFC 4253 section 7). BL-159.
- **Compression** is offered always, so `--compressed-ssh` needs nothing on the server; `zlib`
  starts at `NEWKEYS`, `zlib@openssh.com` at `USERAUTH_SUCCESS`, both bounded as decision 9 says.

**Offered only with `--allow-weak-ssh-algorithms`** (decision 5), appended after the default
entries of each list, and all built by **BL-221** (filed by this task):

| List | Entries | Weakness |
| --- | --- | --- |
| kex | `diffie-hellman-group14-sha1`, `diffie-hellman-group-exchange-sha1`, `diffie-hellman-group1-sha1` | SHA-1; group 1 is 1024-bit |
| host key | `ssh-rsa` (and `ssh-rsa-cert-v01@openssh.com` with `--hostcert`), `ssh-dss` for a DSA host key | SHA-1 signatures; DSA 1024 |
| cipher | `aes256-cbc`, `rijndael-cbc@lysator.liu.se`, `aes192-cbc`, `aes128-cbc`, `3des-cbc`, `arcfour128`, `arcfour` | CBC, 64-bit-block 3DES, RC4 (`arcfour` from BL-224's `Surl.Cryptography.Rc4`) |
| MAC | `hmac-sha1-etm@openssh.com`, `hmac-sha1`, `hmac-sha1-96`, `hmac-md5`, `hmac-md5-96` | SHA-1, MD5, truncation |

With it, RSA host and user keys shorter than 2048 bits and DSA user keys are also accepted.
Every entry of the measured lists is thereby assigned: none is left out. The Linux and macOS
builds' OpenSSL lists (BL-172) add `blowfish-cbc`, `cast128-cbc`, `hmac-ripemd160` and
`hmac-ripemd160@openssh.com`; [ADR-0061](ADR-0061-blowfish-cast-128-and-ripemd-160-for-curls-openssl-builds.md)
appends them to this table's cipher and MAC rows, in that order, and BL-254 to BL-258 build them.

#### 2.1 Strict key exchange and `ext-info`

- **Strict kex** (OpenSSH `PROTOCOL`, "strict key exchange", the Terrapin fix, CVE-2023-48795):
  the server always lists `kex-strict-s-v00@openssh.com`, and when the client's first `KEXINIT`
  lists `kex-strict-c-v00@openssh.com` (curl's does) the connection is strict: the client's
  `KEXINIT` must be its first packet, any other message before the first `NEWKEYS` is
  `DISCONNECT` 2 (BL-159), and each direction's sequence number is reset to 0 after each
  `NEWKEYS` (BL-160). A sequence number that would wrap during the initial key exchange is
  `DISCONNECT` 2. Without the client's marker, RFC 4253's rules apply unchanged.
- **`ext-info-c`** (RFC 8308): when the client's first `KEXINIT` lists it, the server sends
  `SSH_MSG_EXT_INFO` right after its first `NEWKEYS`, with one extension, `server-sig-algs`,
  listing the user-key signature algorithms it verifies, in decision 2's host-key order:
  `ssh-ed25519` (once BL-168 lands), `ecdsa-sha2-nistp256`, `ecdsa-sha2-nistp384`,
  `ecdsa-sha2-nistp521`, `rsa-sha2-512`, `rsa-sha2-256`, then `ssh-rsa` and `ssh-dss` with
  `--allow-weak-ssh-algorithms`. libssh2 1.11 signs with an RSA key using `rsa-sha2-*` only when
  `server-sig-algs` names it, so this is what keeps curl's RSA logins off SHA-1. BL-162 sends it.
  The server lists no `ext-info-s`: it takes no extension from the client.
- **Re-keying** (RFC 4253 section 9, RFC 4344 section 3.1): a client's `KEXINIT` is answered at
  any time after the first exchange; the server starts one itself after 1 GiB in either direction
  or one hour since the last exchange. BL-161.

#### 2.2 Transport messages and re-exchange, as BL-161 built them

Decided by Claude under Stewart's delegation (root `CLAUDE.md`, "Decisions"), 2026-09-29, in
BL-161 (FR-039), and recorded here on 2026-09-30 by BL-236, because BL-155 held
`Documentation/Planning/Decisions` while BL-161 ran. `SshProtocolServer` and
`SshTransportHandshake` say the same in their XML docs.

1. **An unknown message is answered `SSH_MSG_UNIMPLEMENTED`.** After `NEWKEYS`, a message the
   server does not know - a key exchange method message or `NEWKEYS` outside a key exchange
   included - is answered `UNIMPLEMENTED` carrying the sequence number of the packet it answers.
   Why: RFC 4253 section 11.4 requires it, and OpenSSH answers those messages the same way, so a
   client that probes with one gets the reply it expects rather than a dropped connection.
2. **`SERVICE_REQUEST` was a placeholder until BL-162.** Before user authentication was built,
   `SERVICE_REQUEST` was answered `DISCONNECT` 11 `BY_APPLICATION`, `User authentication not
   implemented`: one more row among decision 9's placeholders. Why: it follows those
   placeholders' pattern; `DISCONNECT` 7 was not used because decision 9 keeps 7 for a service
   other than `ssh-userauth`. BL-162 has since replaced it with the `ssh-userauth` service.
3. **The re-exchange limits are checked between the client's packets.** Before reading each
   client message the server asks whether 1 GiB has passed in either direction or an hour under
   one set of keys (`SshReExchangeLimits`), and starts a re-exchange if so. An idle connection is
   therefore re-keyed when it next sends. Why: the check sits in the one loop that reads the
   client, so no timer races that reader for the connection; the head and idle timeouts bound
   an idle connection meanwhile.
4. **Strict key exchange's ordering rule holds for the first exchange only.** No `IGNORE`,
   `DEBUG` or `UNIMPLEMENTED` is allowed during the first key exchange of a strict connection;
   during a re-exchange they are skipped. The sequence numbers are reset to 0 after every
   `NEWKEYS`, re-exchanges included. Why: OpenSSH's `PROTOCOL` states the ordering rule for the
   initial exchange, which is what the Terrapin attack (CVE-2023-48795) targets, and the reset
   after each `NEWKEYS`, as decision 2.1 says.
5. **During a server-started re-exchange, an unexpected message before the client's `KEXINIT`
   is `DISCONNECT` 2.** Only `IGNORE`, `DEBUG` and `UNIMPLEMENTED` are skipped in that window.
   Why: when BL-161 was built no channel existed, so no other message could rightly arrive
   there. Replaced by [ADR-0060](ADR-0060-messages-before-the-clients-kexinit-in-a-server-started-ssh-re-exchange.md)
   (BL-237): RFC 4253 section 9 lets the client keep sending until it sees the server's
   `KEXINIT`, so such a message is now held and answered after `NEWKEYS`; only a key exchange
   message there is still `DISCONNECT` 2.

#### 2.3 The weak algorithms, as BL-221 built them

Decided by Claude under Stewart's delegation (root `CLAUDE.md`, "Decisions"), 2026-09-30, in
BL-221 (FR-039). `SshAlgorithmOffer`, `SshUserKeySignature` and `SshProtocolServer` say the same
in their XML docs.

1. **The setting is the offer's.** `SshAlgorithmOffer.Default(..., allowWeakAlgorithms)` appends
   decision 2's weak entries and sets the offer's `AllowsWeakAlgorithms`, which the server also
   reads for `server-sig-algs` and for user keys. Why: the offer is already the one record the
   transport reads its lists from, so one value decides both what is listed and what is accepted,
   and they cannot disagree.
2. **Without the option, a weak user key is refused before the policy sees it.** A `publickey`
   request naming `ssh-rsa` or `ssh-dss`, or an RSA key shorter than 2048 bits under any
   algorithm, is answered `USERAUTH_FAILURE`, counted like any refused request, whether it is a
   query or signed, and the policy is not asked. Why: it is how the server already answers an
   algorithm it does not verify, so a client learns nothing more from a weak key than from an
   unknown one, and a query cannot win a `PK_OK` for a key its signature could never pass.
3. **`ssh-rsa` host signatures come from every RSA host key.** An RSA key lists `rsa-sha2-512`,
   `rsa-sha2-256` and `ssh-rsa`; the offer keeps `ssh-rsa` only with the option. A DSA host key
   (`SshHostKey.FromDsa`) must have a 160-bit q, since the `ssh-dss` signature holds 160-bit r and
   s. Reading a DSA key from a `--hostkey` file is BL-248's.
4. **Stream ciphers pad to 8 bytes; CBC chains across packets.** `arcfour` and `arcfour128` use a
   block size of 8 (RFC 4253 section 6); each CBC direction's next packet chains from the last
   ciphertext block of the one before, as RFC 4253 section 6.3 and OpenSSH do. Why: both are what
   the RFCs require of a peer, so libssh2 interoperates.

### 3. Two new hand-built libraries

RC4 (for `arcfour`, `arcfour128`) and OpenSSH's `bcrypt_pbkdf` (for encrypted `openssh-key-v1`
host keys, decision 4) are not in the BCL, so each is built by hand in its own library, as the
root `CLAUDE.md` requires: **`Surl.Cryptography.Rc4`** (BL-224) and
**`Surl.Cryptography.BcryptPbkdf`** (BL-220, with its Blowfish inside it). They join ADR-0002
decision 3's table referencing nothing, and `Surl.Protocol.Ssh` references them. How the
algorithms compose into SSH stays in `Surl.Protocol.Ssh`, as ADR-0048 decision 3 says.

### 4. The host keys

**Source.** `--hostkey <file>`, repeatable: each names one private key file. The name follows
curl's "host public key" (`--hostpubsha256`, `--hostpubmd5`) and OpenSSH's `HostKey`; curl's
`--key` already means the server's TLS key in surl (ADR-0010), so SSH gets its own.

- **Formats**, recognised by content: OpenSSH `openssh-key-v1` (`-----BEGIN OPENSSH PRIVATE
  KEY-----`, what `ssh-keygen` writes; OpenSSH `PROTOCOL.key`), PKCS#8 (`-----BEGIN PRIVATE
  KEY-----`), PKCS#1 RSA (`-----BEGIN RSA PRIVATE KEY-----`) and SEC1 EC (`-----BEGIN EC PRIVATE
  KEY-----`), each with one key. Key types: RSA (at least 2048 bits), ECDSA on P-256, P-384 or
  P-521, Ed25519, and DSA only with `--allow-weak-ssh-algorithms`.
- **Encrypted keys** take their passphrase from **`--pass`**, which already means "passphrase for
  the private key" (curl's name): it now applies to `--key` and to every `--hostkey`. An encrypted
  PKCS#8 (`-----BEGIN ENCRYPTED PRIVATE KEY-----`) is read with the BCL; an encrypted
  `openssh-key-v1` (`bcrypt` KDF) is decrypted with BL-220's `bcrypt_pbkdf` (BL-223). How BL-223
  reads it, decided by Claude under Stewart's delegation (2026-09-30), following OpenSSH's
  `sshkey.c` (`private2_decrypt`), the reader `ssh-keygen` writes for:
  - The ciphers read are the six `ssh-keygen -Z` writes today (`aes128-ctr`, `aes192-ctr`,
    `aes256-ctr`, `aes128-gcm@openssh.com`, `aes256-gcm@openssh.com`,
    `chacha20-poly1305@openssh.com`) and, because the transport already builds them for
    `--allow-weak-ssh-algorithms`, the CBC and `arcfour` ciphers older OpenSSH releases wrote.
    Any other `ciphername`, and any `kdfname` but `bcrypt`, is `not a private key surl can read`:
    the table below has no other words for a key surl cannot read, and none is needed.
  - The passphrase is UTF-8 encoded, as for PKCS #8. An empty `--pass` is `--pass does not
    decrypt the key`, not `give --pass`: OpenSSH treats an empty passphrase as a wrong one, and
    `bcrypt_pbkdf` takes no empty password.
  - A wrong passphrase shows as an AEAD tag that does not verify, or, for the other ciphers, as
    the private section's two check integers differing; both are `--pass does not decrypt the
    key`. An empty salt, a salt longer than `bcrypt_pbkdf` takes, a round count of 0 or above
    2^31 - 1, an encrypted section that is not whole cipher blocks, and a missing tag are
    `not a private key surl can read`.
- **At most one key per key type** (`ssh-rsa`, each ECDSA curve, `ssh-ed25519`, `ssh-dss`); all
  are offered together, and the client's host-key list picks one.
- **`--hostcert <file>`**, repeatable: an OpenSSH host certificate (`*-cert.pub`,
  `PROTOCOL.certkeys`, type host) for one of the `--hostkey` keys, offered as decision 2 says.
  Its validity dates are not checked by the server: the client judges them. Built by BL-222.
- **Read when**: after the command line is read and before any listener binds (ADR-0031
  decision 7's order), whenever the options are given, whether or not an `scp` or `sftp` URL is,
  so a bad file is found at once. Reading the files is `Surl.Console`'s (BL-171); the parsers
  (BL-160, BL-168, BL-222, BL-223) take bytes and return typed refusals.

**No host key.** A start with an `scp://` or `sftp://` listen URL and neither `--hostkey` nor
`--throwaway-hostkey` is refused before any listener binds, as a secure listen URL without
`--cert` is (ADR-0032 section 10). **`--throwaway-hostkey`** makes one RSA 3072-bit key in memory
at start, only when an `scp` or `sftp` URL is served and at most once; RSA because every pinned
build's host-key list has `rsa-sha2-*` (the WinCNG build has nothing else). It is a loosening
option (decision 11 warns), since a client must pin it or skip the check.

**Refusals**, all before any listener binds, in the `surl: ` form of ADR-0007 section 5, with no
`try` line (the command line itself was read), `<path>` as given, and no text holding key
material. 37 and 2 follow ADR-0032 section 2's split: a file that cannot be read, and a
configuration surl cannot act on.

| Case | Exit | Text after `surl: ` |
| --- | --- | --- |
| An `scp`/`sftp` listen URL with no host key | `FailedInit` (2) | `(2) <listen url> needs a host key: give --hostkey <file>, or --throwaway-hostkey for a throwaway one` (first such URL, written as ADR-0007 section 7's status line writes it) |
| `--throwaway-hostkey` with `--hostkey` (after the whole command line is read) | 2 | `option --throwaway-hostkey: cannot be used with --hostkey`, then the `try` line |
| Missing, a directory, or unreadable | `CouldNotReadFile` (37) | `(37) Could not read host key <path>` |
| Not one private key in a format above | 2 | `(2) Host key <path>: not a private key surl can read` |
| Encrypted, no `--pass` | 2 | `(2) Host key <path>: the key is encrypted; give --pass` |
| Encrypted, `--pass` does not decrypt it | 2 | `(2) Host key <path>: --pass does not decrypt the key` |
| RSA shorter than 2048 bits, or DSA, without `--allow-weak-ssh-algorithms` | 2 | `(2) Host key <path>: <key type> keys of <bits> bits need --allow-weak-ssh-algorithms` |
| Another key type | 2 | `(2) Host key <path>: key type <type> is not supported` |
| A second key of one type | 2 | `(2) Host key <path>: a <key type> host key is already given by <other path>` |
| `--hostcert`: missing, a directory, unreadable | 37 | `(37) Could not read host certificate <path>` |
| `--hostcert`: not an OpenSSH host certificate | 2 | `(2) Host certificate <path>: not an OpenSSH host certificate` |
| `--hostcert`: certifies no `--hostkey` key | 2 | `(2) Host certificate <path>: certifies no --hostkey key` |

No new `SurlExitCode` member is needed.

### 5. The options

| Long | Argument | Meaning | Default | Negatable | Repeats | `--help` description (at most 34 characters) | Categories until BL-171 |
| --- | --- | --- | --- | --- | --- | --- | --- |
| `--hostkey` | `<file>` | An SSH host private key (decision 4) | none | no | **adds** a key each time | `SSH host private key file` | `auth` |
| `--hostcert` | `<file>` | An OpenSSH host certificate | none | no | adds | `SSH host certificate file` | `auth` |
| `--throwaway-hostkey` | none | Make a throwaway RSA host key when no `--hostkey` is given | off | yes | later wins | `Throwaway SSH host key (warns)` | `security`, `testing` |
| `--authorized-keys` | `<user:file>` | The public keys a user may log in with (decision 6) | none | no | adds | `SSH public keys a user may use` | `auth` |
| `--allow-weak-ssh-algorithms` | none | Also offer decision 2's weak algorithms | off | yes | later wins | `Offer weak SSH algorithms (warns)` | `security` |
| `--pass` (existing) | `<phrase>` | Now also decrypts `--hostkey` files | none | no | last wins | `Passphrase for --key and --hostkey` | unchanged |

- `<file>` arguments follow ADR-0007 section 2 (an empty argument refused while parsing).
- `--throwaway-hostkey` is in `security` as well as `testing`: every option that loosens security
  for tests is also a security option (ADR-0034, as `--self-signed` is), and
  `AiHelpFactsTests.LoosensSecurityForTestsOnly_IsExactlyTheFiveTestingOptions` holds it to that.
- BL-171 adds the `ssh` category (decision 12) to every option above and to each existing option
  the SSH server reads (ADR-0034 decision 1).
- Until BL-171 composes the SSH server, `Surl.Console` refuses a start that gives any of the new
  options with `FailedInit`, `surl: (2) --<option> is not available in this build`, no `try`
  line (ADR-0032 section 1's precedent); `--hostcert`'s refusal stays until BL-222. BL-158 parses
  them, with their help, manual and `--aihelp` facts.

### 6. User authentication

**Methods**, named in every `SSH_MSG_USERAUTH_FAILURE` in this order, `partial success` false:
**`publickey,password,keyboard-interactive`**. The list is the same whatever is configured, so it
tells a peer nothing about the accounts (ADR-0006 section 3). `hostbased` (RFC 4252 section 9) is
not offered: curl's command line has no option that names a client host key for it, so no curl
exchange needs it, and a server-side list of trusted client hosts would be trust surl cannot
check. No `SSH_MSG_USERAUTH_BANNER` is sent.

- **`none`**: refused (the list above), not delayed, no note - except under `--allow-anonymous`,
  where it is `USERAUTH_SUCCESS` at once. Since curl starts with `none`, an anonymous surl logs
  every curl client in without a credential ever being sent.
- **`password`** (RFC 4252 section 8): checked through decision 7's contract. SSH encrypts before
  it authenticates, so the password is **not** a plain-text secret and `--allow-plaintext-auth`
  plays no part (ADR-0032, "Protocol servers not yet built", criterion 3).
  `SSH_MSG_USERAUTH_PASSWD_CHANGEREQ` is never sent; a change request is refused.
- **`keyboard-interactive`** (RFC 4256): one `SSH_MSG_USERAUTH_INFO_REQUEST` with empty name and
  instruction and one prompt `Password: `, echo off; the one response is checked as a password.
  curl uses it only when `password` failed or is not offered; offering it keeps a client that
  only speaks it able to log in.
- **`publickey`** (RFC 4252 section 7): the query form (no signature) is answered
  `SSH_MSG_USERAUTH_PK_OK` when the key is authorized for the user, else `USERAUTH_FAILURE`; the
  signed form is verified by the SSH server itself over the session identifier and the request,
  with the algorithm the request names (`ssh-ed25519`, `ecdsa-sha2-*`, `rsa-sha2-*`, and `ssh-rsa`,
  `ssh-dss` only with `--allow-weak-ssh-algorithms`), and then decided by the contract.
- **The user name and service** are fixed by the first request: a later request naming another
  user or service is `DISCONNECT` 2 (as OpenSSH does). The service must be `ssh-connection`, else
  `DISCONNECT` 7. The user name is UTF-8 (RFC 4252 section 5); a name that is not is refused like a
  wrong password, with no user in the note (ADR-0038 section 6).
- **Attempts**: six refused requests of any method but `none` (a refused public-key query counts)
  end the connection with `DISCONNECT` 14 after the sixth `USERAUTH_FAILURE`, as OpenSSH's
  `MaxAuthTries` 6 does. Each refused credential is delayed 1 second inside `Surl.Authentication`
  (ADR-0032 section 8), and the whole login runs under the head timeout (decision 9).
- **Accounts.** A password login matches an account from `--user`/`--user-file` with a name
  (never an empty-name Bearer account). A public-key login matches `--authorized-keys`. With no
  account and no authorized key configured, every login is refused (ADR-0032 criterion 2).
  "No such user", "wrong password", "key not authorized" and "nothing configured" answer the same.
- **`--allow-anonymous`** means for SSH what it means everywhere: any login, or none, is accepted
  without checking - `none` succeeds, a password or keyboard-interactive answer is accepted, a
  public-key query is answered `PK_OK` and a signed request accepted whatever its signature -
  all `AcceptedUnchecked`, with no note (ADR-0038 section 5).

**`--authorized-keys <user:file>`**, repeatable: split at the first `:` as `--user` is (so a
Windows path after it keeps its drive colon); the user is an account name for SSH public-key
logins, which need not also have a password. Refused while parsing, with ADR-0032 section 1's
rules (the `try` line follows): no `:` - `option <name>: expected <user:file>`; an empty user -
`option <name>: the user name is empty`; a control character in the user - `option <name>: the user
name holds a control character`; an empty file part - `option <name>: blank argument where content
is expected`; a user given twice - `option <name>: user <user> is given twice`.

**The file is OpenSSH's `authorized_keys` format** (sshd(8), "AUTHORIZED_KEYS FILE FORMAT"), so a
user's own `~/.ssh/authorized_keys` can be named as it is: UTF-8, lines split as ADR-0032
section 2 splits them, blank lines and `#` comments skipped, every other line
`<key type> <base64 key blob> [comment]`, separated by spaces or tabs. Key types: `ssh-ed25519`,
`ecdsa-sha2-nistp256`, `ecdsa-sha2-nistp384`, `ecdsa-sha2-nistp521`, `ssh-rsa` (an RSA key,
signed with `rsa-sha2-*`) and `ssh-dss`; the blob's own type string must equal the line's. A key
is compared as its exact blob (RFC 4253 section 6.6) with `FixedTimeEquals`. The per-key options
OpenSSH allows before the type (`from=`, `command=`, `restrict`, ...) are refused rather than
ignored, since ignoring one would grant more than the file says. Parsed by `Surl.Authentication`
(BL-157) from bytes; read by `Surl.Console` (BL-171) at start, before any listener binds:

| Case | Exit | Text after `surl: ` |
| --- | --- | --- |
| Missing, a directory, or unreadable | 37 | `(37) Could not read authorized keys <path>` |
| A line without a key type and a key | 2 | `(2) Authorized keys <path>, line <n>: expected <key type> <key>` |
| Options before the key type | 2 | `(2) Authorized keys <path>, line <n>: key options are not supported` |
| An unknown key type (`sk-*` and certificates included) | 2 | `(2) Authorized keys <path>, line <n>: key type <type> is not supported` |
| The key is not base64, or its blob is malformed or of another type | 2 | `(2) Authorized keys <path>, line <n>: the key is malformed` |
| Not UTF-8 | 2 | `(2) Authorized keys <path>, line <n>: not UTF-8` |

A file with no keys is not an error. `<type>` is escaped as ADR-0006 section 3 escapes a peer's
bytes.

### 7. The contract

All in `Surl.Protocol.Abstractions.UnitLibrary`, namespace `Surl.Protocol.Abstractions`, one
public type per file, shared-framework types only; BL-156 adds them. It is **a new interface
beside `IAuthenticationPolicy`**, as ADR-0049's `IMailAuthenticationPolicy` is, so no existing
implementer changes: `IAuthenticationPolicy`, `Surl.Authentication`'s `AuthenticationPolicy` and
the test doubles in `Surl.Protocol.Http.UnitTests` and `Surl.Protocol.Mqtt.UnitTests` are
untouched. `AnonymousAuthenticationPolicy` additionally implements it (BL-156), and
`AuthenticationPolicy` does once BL-157 lands. `Surl.Console` passes the same object to the SSH
server as this interface.

```csharp
public interface ISshAuthenticationPolicy
{
    // "none": AcceptedUnchecked under --allow-anonymous, otherwise Refused. Never delayed, never noted.
    SshLoginVerdict CheckSshNoneLogin(SshNoneLogin login);

    // "password" and "keyboard-interactive": the password is not plain-text (SSH encrypts first).
    ValueTask<SshLoginVerdict> CheckSshPasswordLoginAsync(SshPasswordLogin login, CancellationToken cancellationToken);

    // "publickey": is this key authorized for this user; the server has already judged the signature.
    ValueTask<SshLoginVerdict> CheckSshPublicKeyLoginAsync(SshPublicKeyLogin login, CancellationToken cancellationToken);
}

public sealed record SshNoneLogin(
    string? UserName);                      // null when the name sent is not UTF-8

public sealed record SshPasswordLogin(
    string Method,                          // "password" or "keyboard-interactive", as on the wire
    string? UserName,                       // null when the name sent is not UTF-8
    ReadOnlyMemory<byte> Password);         // as sent (UTF-8, RFC 4252 section 8)

public sealed record SshPublicKeyLogin(
    string? UserName,                       // null when the name sent is not UTF-8
    string SignatureAlgorithm,              // the request's algorithm name, e.g. "rsa-sha2-256"
    ReadOnlyMemory<byte> PublicKeyBlob,     // RFC 4253 section 6.6, as sent
    SshPublicKeyProof Proof);

public enum SshPublicKeyProof
{
    None,                   // the query form: is the key acceptable? Never delayed, never noted
    ValidSignature,         // signed, and the server verified the signature
    InvalidSignature,       // signed, and the signature did not verify: refused, delayed, noted
}

public enum SshLoginOutcome
{
    Accepted,               // checked, and matches an account (or an authorized key)
    AcceptedUnchecked,      // --allow-anonymous (ADR-0038)
    KeyAcceptable,          // a public-key query whose key is authorized: send USERAUTH_PK_OK
    Refused,                // send USERAUTH_FAILURE; decided after the 1-second delay when a credential was checked
}

public sealed record SshLoginVerdict(
    SshLoginOutcome Outcome,
    string? AccountName,                    // the account logged in when Accepted; otherwise null
    CheckedLogin? CheckedLogin);            // the login note to write; null when nothing was checked
```

- **The server owns** the RFC 4252 framing, the method list, the attempt count, the fixed user
  and service, and the signature check (with the key and algorithm the request names, over RFC
  4252 section 7's signed data); the policy owns which accounts and keys exist, every comparison,
  the delay and the note. A `KeyAcceptable` answer to a signed request is treated as `Refused`
  (fail closed), and so is any outcome the server does not know.
- **Delay and note** (ADR-0032 section 8, ADR-0038): `Refused` for a password, a keyboard
  interactive answer or a signed public key is decided after the 1-second delay and carries a
  note; `Accepted` carries a note; a public-key query, `none` and `AcceptedUnchecked` carry none
  and are not delayed. The server writes `CheckedLogin.Note` to its exchange log before it
  answers, whenever it is not `null`.
- **The `CheckedLogin` words** (ADR-0038 section 4): the method is the RFC 4252 method name as on
  the wire - `password`, `keyboard-interactive` or `publickey` - and the user is the name sent,
  left out when it is not UTF-8: `Login accepted: publickey alice`, `Login refused: password bob`.
- **`AnonymousAuthenticationPolicy`** (the shared test double) answers `none`, every password and
  every signed key `AcceptedUnchecked` and every query `KeyAcceptable`, with no note, so curl
  completes its login in one `none` request.

### 8. The host-key fingerprints the operator sees

`Listening on ...` is untouched (ADR-0007 section 7). With `-v`, once at start, before the first
`Listening on` line, surl notes each host key it serves:

```
Serving SSH host key <key type>, --hostpubsha256 <base64> --hostpubmd5 <hex>
```

- `<key type>` is the blob's type string (`ssh-rsa`, `ecdsa-sha2-nistp256`, `ssh-ed25519`, ...);
  `<base64>` is the SHA-256 of the public-key blob, base64 with its padding, and `<hex>` the MD5
  of the blob, 32 lower-case hex digits, so each value can be pasted after the curl option it
  follows (curl compares either SHA-256 form and the MD5 case-insensitively, see Context). The
  same values are what OpenSSH prints as `SHA256:<base64 without padding>` and `MD5:<hex with
  colons>`.
- With `--throwaway-hostkey` the startup warning (decision 11) carries the SHA-256 value too, so
  the operator sees it at the default log level.
- **How tests pass the check**: BL-172 passes `--hostpubsha256` with the value from this note
  (read from surl's verbose output) and points `HOME` and `USERPROFILE` at a temporary directory
  so neither the operator's `known_hosts` nor their `id_rsa` is used; `-k` is the fallback only
  for measuring what curl does without a pin.

### 9. Limits and `SSH_MSG_DISCONNECT`

ADR-0006 governs. An SSH packet is a framed message:

- **`packet_length` + 4 above `--max-message`** (1 MiB by default, above RFC 4253 section 6.1's
  35000-byte floor) is refused before the body is read; so is a length that is not a multiple of
  the block size or leaves fewer than 4 padding bytes.
- **The head timeout** (`--head-timeout`, 30 s) covers everything from accept to
  `USERAUTH_SUCCESS`: identification, the first key exchange and user authentication. OpenSSH's
  `LoginGraceTime` does the same.
- **A decompressed payload** is counted against `--max-message` and stopped the moment it passes.
- **Channels**: at most 10 open per connection (OpenSSH's `MaxSessions`); each granted a window
  of 2097152 bytes and a maximum packet of 32768 bytes, the window re-granted once half is used;
  never more buffered than granted. A further `CHANNEL_OPEN` gets `OPEN_FAILURE` 4
  (`SSH_OPEN_RESOURCE_SHORTAGE`). Other channel types get 1 (`ADMINISTRATIVELY_PROHIBITED`) for
  `direct-tcpip`, `forwarded-tcpip` and `x11`, 3 (`UNKNOWN_CHANNEL_TYPE`) for the rest; `pty-req`,
  `env`, `shell`, `x11-req` and forwarding requests are answered `CHANNEL_FAILURE` or
  `REQUEST_FAILURE` when a reply is wanted. BL-163.

Every `DISCONNECT` has an empty language tag and a fixed description, written with ADR-0006
section 5's one-second deadline and followed by a graceful close:

| Cause | Reason code (RFC 4253 section 11.1) | Description |
| --- | --- | --- |
| The client's identification line is bad or too long, or its version is not 2.0 | 8 `PROTOCOL_VERSION_NOT_SUPPORTED` | `Protocol version not supported` |
| A packet past `--max-message`, a malformed packet or message, a message out of order (strict kex included), a changed user or service, a peer past its channel window | 2 `PROTOCOL_ERROR` | `Protocol error` |
| No common algorithm in a list; a group-exchange range no group fits | 3 `KEY_EXCHANGE_FAILED` | `No common algorithm` / `No group fits the requested range` |
| A MAC or AEAD tag that does not verify | 5 `MAC_ERROR` | `MAC error` |
| A payload that does not decompress, or decompresses past `--max-message` | 6 `COMPRESSION_ERROR` | `Compression error` |
| A `SERVICE_REQUEST` other than `ssh-userauth` (before login) or a login for a service other than `ssh-connection` | 7 `SERVICE_NOT_AVAILABLE` | `Service not available` |
| The sixth refused login | 14 `NO_MORE_AUTH_METHODS_AVAILABLE` | `Too many authentication failures` |
| The `NEWKEYS` placeholders BL-159 and BL-160 use until the next task lands, and the `SERVICE_REQUEST` placeholder BL-161 used until BL-162 landed (decision 2.2) | 11 `BY_APPLICATION` | `Key exchange not implemented` / `Packet protection not implemented` / `User authentication not implemented` |

- The description names no algorithm, user or path: a peer learns nothing it did not send
  (ADR-0006 section 3). `DISCONNECT` 3 does not say which list failed; the verbose note does.
- **Not answered with a `DISCONNECT`** (ADR-0006 section 5's framed-protocol column): the head
  timeout, the idle timeout and `--max-time` close with no bytes, and a connection past a
  connection limit is closed with no bytes before the identification line, noted by ADR-0028's
  `NoteOutsideExchange`.
- A `DISCONNECT` from the client ends the connection without a reply.

### 10. The verbose notes

`Surl.Protocol.Ssh` writes these notes at `-v` (ADR-0033), each peer-supplied part escaped by
ADR-0006 section 3; the engine's `BytesReceived`/`BytesSent` and `--trace` dumps stay the bytes
on the wire, which after `NEWKEYS` are ciphertext. No decrypted dump is written: a
`USERAUTH_REQUEST` holds a password.

| When | Note |
| --- | --- |
| The client's identification line is read | `SSH client identification: <line without its ending>` |
| The first key exchange is agreed | `SSH negotiated kex <kex>, host key <alg>, cipher <c2s>/<s2c>, MAC <c2s>/<s2c>, compression <c2s>/<s2c>, strict kex <on\|off>` (`implicit` for the MAC of an AEAD cipher) |
| A key exchange fails to agree | `SSH no common <kex\|host key\|cipher\|MAC\|compression> algorithm; client offered <list>` |
| A re-exchange starts | `SSH key re-exchange started by the <client\|server>` |
| A login request other than `none` | `SSH login request: <method> for <user>` (and for `publickey`: `, key <key type> SHA-256 <base64>`, the key blob's hash as decision 8 writes it) |
| A login is decided | the contract's `CheckedLogin.Note` (decision 7) |
| A `DISCONNECT` is sent or received | `SSH disconnect sent: <code> <description>` / `SSH disconnect received: <code> <description>` |

Channel notes (`exec` commands, subsystems, exit status) are BL-155's and BL-163's. Never in any
note: a password, a keyboard-interactive answer, a private key, a shared secret, the exchange hash,
the session identifier or a session key (ADR-0032 section 8).

### 11. Warnings

ADR-0032 section 9's startup warnings grow by two lines, after the `--self-signed` line, in this
order:

```
surl: warning: --throwaway-hostkey: serving a throwaway SSH host key (--hostpubsha256 <base64>); clients must pin it or skip the check (curl -k)
surl: warning: --allow-weak-ssh-algorithms: SHA-1, MD5, CBC, RC4, 3DES and 1024-bit Diffie-Hellman SSH algorithms are offered
```

The first is written only when the throwaway key is made (an `scp` or `sftp` URL is served), the
second whenever the option is given.

### 12. The help category

One category for both schemes, **`ssh`**, described **`SSH protocol`**: curl 8.21.0's own
category for `scp` and `sftp`, measured (`curl --help ssh` prints `ssh: SSH protocol`). ADR-0034
decision 1 names a category after a scheme family; `scp` and `sftp` are two schemes of one
protocol with no secure `s` form, and curl's name is the one a curl user already knows, so this
is the one departure from that rule's wording, not from its intent. The `--aihelp` topic is
`ssh` too (ADR-0046: one topic per category). BL-171 adds the row, the topic and the option
memberships.

### 13. Who builds what

| Work | Task |
| --- | --- |
| Identification, binary packets, `KEXINIT` and negotiation, strict kex's order rule, `first_kex_packet_follows` | BL-159 |
| `ecdh-sha2-*`, the finite-field and group-exchange kex methods, `ecdsa-sha2-*` and `rsa-sha2-*` host keys, the unencrypted key formats and PKCS#8 encryption, `NEWKEYS`, strict kex's sequence reset | BL-160 |
| AES-CTR, AES-GCM, HMAC-SHA2 and their `-etm` forms, re-keying | BL-161 |
| `ssh-userauth`, the three methods, `EXT_INFO` `server-sig-algs`, attempts | BL-162 |
| Channels, `exec`, `subsystem`, the channel limits | BL-163 |
| `curve25519-sha256`, `curve25519-sha256@libssh.org` | BL-167 |
| `ssh-ed25519` host and user keys | BL-168 |
| `chacha20-poly1305@openssh.com` | BL-169 |
| `zlib@openssh.com`, `zlib` | BL-170 |
| The decision 7 contract, `AnonymousAuthenticationPolicy` | BL-156 |
| `AuthenticationPolicy`'s SSH checks, the `authorized_keys` parser | BL-157 |
| The decision 5 options, help, manual and AI help, the "not available" refusals | BL-158 |
| Composition, the files read at start, the refusals of decisions 4 and 6, the fingerprint note and warnings, the `ssh` category | BL-171 |
| Proof against the pinned builds, the Linux and macOS `KEXINIT` lists, what curl does with an unknown or changed host key and with a refused login | BL-172 |
| RC4 in `Surl.Cryptography.Rc4` | BL-224 (filed by this task) |
| `bcrypt_pbkdf` in `Surl.Cryptography.BcryptPbkdf` | BL-220 (filed by this task) |
| The weak algorithms behind `--allow-weak-ssh-algorithms` | BL-221 (filed by this task) |
| Host certificates, `--hostcert` | BL-222 (filed by this task) |
| Encrypted `openssh-key-v1` host keys | BL-223 (filed by this task; its choices are in decision 4) |
| `blowfish-cbc`, `cast128-cbc`, `hmac-ripemd160`, `hmac-ripemd160@openssh.com` and their primitives | BL-254 to BL-258 (filed by BL-252; ADR-0061) |

## Alternatives considered

- **Offering the weak algorithms by default**, since curl lists them: every pinned build prefers
  a strong entry that surl offers, so the default would only serve other clients with SHA-1, CBC
  or RC4; secure by default (Stewart, 2026-09-29) puts them behind a named, warned option.
- **Leaving the weak algorithms and host certificates out**: the root `CLAUDE.md` rules it out;
  each has its task.
- **Reusing `--key` for the SSH host key**, as curl's client uses `--key` for both TLS and SSH:
  surl's `--key` is the TLS key already, and one process serving `https` and `sftp` would need
  two keys under one name.
- **Reusing `--self-signed` for a throwaway host key**: it names a certificate; an SSH host key
  is not one, and one option switching on two throwaway secrets would say less than it does.
- **Generating a host key and keeping it under `.surl/`**, as `ssh-keygen -A` does for sshd: a
  persisted secret the operator never asked for; `--hostkey` with a file they made says what is
  served.
- **A throwaway ECDSA or Ed25519 key**: the Windows reference build's list has only RSA host-key
  algorithms, measured.
- **An `authorized_keys` format with a user column**: the user's own file could not be named as
  it is; `user:file` keeps OpenSSH's format untouched.
- **Ignoring `authorized_keys` options**: ignoring `from=` or `command=` would let a key do more
  than its line allows; refusing says so at start.
- **Not offering `keyboard-interactive`**: a client that speaks only it could not log in; with
  the attempt limit it adds no guesses.
- **Adding the SSH members to `IAuthenticationPolicy`**: every existing implementer and test
  double would change (BL-156 may touch only Abstractions).
- **Sending `DISCONNECT` 12 `TOO_MANY_CONNECTIONS` past a connection limit**: it needs the
  identification exchange first, which is work done for a peer being refused; ADR-0006 closes
  with no bytes.

## Consequences

- BL-156 to BL-172 read their decisions here; BL-155 decides SCP and SFTP on top of this.
- [ADR-0058](ADR-0058-the-ssh-key-exchange-and-host-key-reading-choices-adr-0051-left-open.md)
  records what BL-160 chose where this ADR is silent: bad client public values and
  `GEX_REQUEST_OLD` are `DISCONNECT` 2, the server's ephemeral secrets, encrypted PKCS #8 and
  legacy PEM, Ed25519 and DSA until BL-168 and BL-221, OID-named key types, and the strict-kex
  sequence-number check.
- Decision 2.2 records what BL-161 chose for transport messages and re-exchange; BL-237 replaced
  its fifth choice with ADR-0060 once channels existed.
- Five tasks are filed: BL-220 to BL-224. `Surl.Cryptography.Rc4` and
  `Surl.Cryptography.BcryptPbkdf` join ADR-0002's table.
- `--pass`'s help description becomes `Passphrase for --key and --hostkey` (BL-158).
- `Requirements.md`'s FR-039 and FR-040 read this ADR when BL-171 and BL-172 land.
- Fixtures: this task's `touches` do not include `Surl.Protocol.Ssh.UnitTests`, so the
  recordings live above as hex; BL-159 turns runs D and F into fixtures under
  `Protocols/FileTransfer/Surl.Protocol.Ssh.UnitTests/Fixtures/`, re-recorded with the same command lines.

## Amendment 1 - How `Surl.Console` composes the SSH server (BL-171, recorded by BL-249, 2026-09-30)

Decided by Claude under Stewart's delegation (root `CLAUDE.md`, "Decisions"), 2026-09-30, in
BL-171 (FR-041), and recorded here by BL-249 because this folder was outside BL-171's `touches`.
The code is `Application/Surl.Console/SshHostKeyComposition.cs` and `Application/Surl.Console/CommandLineRunner.cs`.

1. **The host-key note carries the `* ` prefix, and is written only when SSH is served.** Decision
   8's note is written `* Serving SSH host key <key type>, --hostpubsha256 <base64> --hostpubmd5 <hex>`
   (`SshHostKeyComposition.FormatHostKeyNote`), one per served key, from `-v` up, and only when an
   `scp` or `sftp` listen URL is served (`SshHostKeyComposition.WriteStartLines`), though
   `--hostkey` files are read whenever given (decision 4). Why: every verbose note surl writes
   starts `* ` ([ADR-0033](ADR-0033-console-log-levels-trace-dumps-and-the-log-file.md)), as
   [ADR-0020](ADR-0020-how-surl-composes-https.md) decision 4 wrote the throwaway-certificate note
   [ADR-0010](ADR-0010-the-server-side-tls-contract.md) gave without it; and a key no listener
   serves is not being served, so naming it would say something false.
2. **`--allow-weak-ssh-algorithms` stays refused until BL-250.** A start that gives it still ends
   `FailedInit`, `surl: (2) --allow-weak-ssh-algorithms is not available in this build`, beside
   `--hostcert` (until BL-222, decision 5), from `CommandLineRunner.FindUnavailableOption`. Why:
   BL-221, which makes the server offer the weak algorithms, was not done when BL-171 was built,
   and decision 11's warning would then claim algorithms the server does not offer. BL-250 lifts
   the refusal and writes the warning; the host-key reader already receives the option.
3. **The start's refusal order.** After an option this build does not serve and the data
   directory check, the listen URLs are refused in this order: a scheme no server answers (1), a
   URL TLS from the first byte with no certificate (58, ADR-0032 section 10), then an `scp` or
   `sftp` URL with no host key (2, decision 4) (`CommandLineRunner.FindListenUrlRefusal`). Only
   then are files read: the `--user-file`, then each `--authorized-keys` file
   (`AuthenticationComposition.Compose`), then each `--hostkey` file
   (`SshHostKeyComposition.Compose`), all before the data-directory lock is taken and any listener
   binds. Why: a refusal that needs only the command line comes before any file is read, so the
   operator's first error is the cheapest to fix; the missing host key follows the missing
   certificate because both say a listen URL lacks what it needs to prove itself, and the TLS one
   was there first; and the files are read in the order the accounts they describe are built -
   accounts, their keys, then the server's own keys.
4. **The `ssh` category and topic also hold `--directory` and `--pass`.** Besides decision 5's
   options and the existing options the task named, `--directory` (the SSH server serves the
   content store) and `--pass` (it decrypts encrypted `--hostkey` files) are in the `ssh` category
   (`CommandLineOptions`), and so on its `--help` page and `--aihelp` topic. Why: ADR-0034
   decision 1 puts in a category every option the protocol server reads, and the SSH server reads
   both.

## Amendment 2 - How surl serves `--hostcert` host certificates (BL-222, 2026-09-30)

Decided by Claude under Stewart's delegation (root `CLAUDE.md`, "Decisions"), 2026-09-30, in
BL-222 (FR-039), where decisions 2, 4 and 5 are silent. The code is
`Protocols/FileTransfer/Surl.Protocol.Ssh.UnitLibrary/SshHostCertificate.cs`, `SshCertifiedHostKey.cs`, `SshHostKeySet.cs`
and `SshAlgorithmOffer.cs`, and `Application/Surl.Console/SshHostKeyComposition.cs`. Nothing here was measured
from upstream curl: a host certificate is read by surl alone, and the names offered are the ones
decision 2's measured lists already hold.

1. **The certificate names and their order.** A key a `--hostcert` certificate certifies is also
   offered under each of its host-key algorithms with `-cert-v01@openssh.com` added, each just
   before the plain name: `ssh-ed25519-cert-v01@openssh.com`, `ecdsa-sha2-nistp256-cert-v01@openssh.com`
   (and `-nistp384-`, `-nistp521-`), `rsa-sha2-512-cert-v01@openssh.com`,
   `rsa-sha2-256-cert-v01@openssh.com`, and `ssh-rsa-cert-v01@openssh.com` only with
   `--allow-weak-ssh-algorithms` (`SshAlgorithmOffer.Default`). `K_S` is then the certificate blob,
   and the signature is the key's, its blob naming the key's own algorithm (`rsa-sha2-512`, not
   `rsa-sha2-512-cert-v01@openssh.com`), as OpenSSH `PROTOCOL.certkeys` and `PROTOCOL` section 3.1
   have it. Why: decision 2 says "before its plain name", and every pinned build lists each
   certificate name next to its plain one; OpenSSH signs a certificate key exchange that way, so
   libssh2 verifies it.
2. **Certificate types read.** `ssh-rsa-cert-v01@openssh.com`, the three
   `ecdsa-sha2-nistp*-cert-v01@openssh.com` and `ssh-ed25519-cert-v01@openssh.com`. A DSA
   certificate (`ssh-dss-cert-v01@openssh.com`), a security-key certificate (`sk-*`), a user
   certificate (type 1), a file that is not one line of type, base64 blob and optional comment, a
   line whose type is not its blob's, and a blob cut short or running on past its signature are all
   `(2) Host certificate <path>: not an OpenSSH host certificate`. Why: no pinned build's host-key
   list names a DSA or security-key certificate, so none could be served to curl; decision 4 gives
   one text for every certificate surl cannot serve, and the operator's fix is the same for each -
   give the `ssh-keygen -h` certificate of an RSA, ECDSA or Ed25519 `--hostkey` key.
3. **What the server does not judge.** Neither the validity period (decision 4) nor the CA's
   signature, the principals, the critical options or the extensions. Why: the client judges all of
   them against the CA it trusts; a server check would add a second, possibly different, opinion
   and a failure mode curl cannot see.
4. **"Certifies" is byte equality of the public key.** A certificate certifies a `--hostkey` key when
   the key's public key blob (RFC 4253 section 6.6) equals the key type followed by the
   certificate's public-key fields, byte for byte. Why: it is what OpenSSH's `sshkey_equal_public`
   compares, and surl writes each blob canonically.
5. **At most one certificate per certificate type.** A second is
   `(2) Host certificate <path>: a <certificate type> host certificate is already given by <other path>`,
   mirroring decision 4's "at most one key per key type". Why: two certificates of one type would
   offer one algorithm name twice, and only one could be sent.
6. **Read order.** The `--hostcert` files are read after every `--hostkey` file and after the
   throwaway key is made, in command-line order, whenever given (even with no `scp` or `sftp` URL,
   as `--hostkey` files are), all before any listener binds. A certificate can never certify the
   throwaway key, so it is then `certifies no --hostkey key`. Why: a certificate names a key, so the
   keys must be held first; the rest follows Amendment 1 decision 3.
7. **The unavailable-option refusal is gone.** `--hostcert` was the last option
   `CommandLineRunner.FindUnavailableOption` refused (decision 5; Amendment 1 decision 2's
   `--allow-weak-ssh-algorithms` refusal had already been lifted), so the check and its
   `(2) --<option> is not available in this build` text were removed with it, and the exit-code
   guidance for 2 no longer names it.

## Amendment 3 - How the SSH server opens `direct-tcpip` channels when allowed (BL-2663, 2026-12-11)

Decided by Claude under Stewart's delegation (root `CLAUDE.md`, "Decisions"), 2026-12-11, in BL-2663, from the Surly book's
item 1 (`Z:\repos\Surly\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`). It is a **kind A** feature
of an original server ([ADR-0210](ADR-0210-how-surl-serves-what-only-the-curl-ports-client-options-ask-for.md) decisions 1 to
6). The code it plans is `Protocols/FileTransfer/Surl.Protocol.Ssh.UnitLibrary/SshConnectionProtocol.cs` (built by BL-2664),
the option (BL-2665), the hosts (BL-2666) and `--aihelp` (BL-2667).

**Oracle.** RFC 4254 section 7.2 (`direct-tcpip`), section 5.1 (`CHANNEL_OPEN`, reason codes), sections 5.2 and 5.3 (data,
window, `EOF`, `CLOSE`), and RFC 4253 for the transport the channel rides. Pinned upstream curl 8.21.0 has no `--ssh-jump`
(`--help all`, read 2026-12-11) and libssh2 inside it opens no `direct-tcpip` channel, so no upstream run exists. The
Curl port is not a client of an original server and is not evidence. Unit tests replay RFC 4254 bytes. With
forwarding off, "refused with reason 1" is what the code already does.

1. **Two options, both off by default.** `--allow-tcp-forwarding` is a switch with no argument: a logged-in client may open
   `direct-tcpip` channels to **loopback** (`127.0.0.0/8`, `::1` and the name `localhost`), any port.
   `--tcp-forwarding-destination <destination>` is repeatable and widens it. Why two: `surl`'s option grammar gives an option
   one argument type, and `--proxy-allow-origin`'s own words ("also connect to besides loopback") split in the same way;
   a bare switch keeps the common test (a bastion to a loopback service) one flag. `--tcp-forwarding-destination` without
   `--allow-tcp-forwarding` is `(2) --tcp-forwarding-destination needs --allow-tcp-forwarding`, because a list that silently
   did nothing, or that silently turned forwarding on, would hide a mistake. Both are in the `ssh` and `security`
   categories, and both are read from a `-K` file. Without `--allow-tcp-forwarding` nothing changes: every `direct-tcpip`
   is refused with reason 1 as today.
2. **Destination grammar** (`<destination>`): `*` (every host and port), or `<host>[:<ports>]`, where `<host>` is a DNS
   name (matched case-insensitively and exactly, no wildcard), an IPv4 or IPv6 address, or an address with `/prefix` (a
   range, as `--proxy-allow-origin` takes it), an IPv6 address in brackets when `:<ports>` follows; `<ports>` is `<port>`,
   `<low>-<high>` or `*`, 1 to 65535, and absent means any port. Examples: `127.0.0.1:8080`, `db.test:5432`,
   `10.1.0.0/16:443`, `[::1]:8000-8100`, `*`. Anything else is `(2) --tcp-forwarding-destination: not a destination`.
   A destination decides on the **host string in the channel request** (RFC 4254 section 7.2 sends a host name or address
   as text) and the port; a listed name is matched as text, and the `AllowedOriginRule` of decision 3 also judges every
   address the name resolves to.
3. **How the channel reaches the destination.** Through `IOriginConnector` (`Surl.Protocol.Abstractions`, ADR-0088
   decision 2), the seam the HTTP proxy and SOCKS use, so the SSH library constructs no socket and its tests use
   `InMemoryOriginConnector`. `Surl.Composition` hands the SSH server a connector built over an `AllowedOriginRule` that is
   `LoopbackOnly` widened by every range or `*` listed (a listed name widens nothing: its addresses must already pass),
   so the connector's rule is a second check on the addresses; the SSH server's own check on the text and port is the first.
   `SshForwardingRule` (new, in `Surl.Protocol.Ssh.UnitLibrary`) holds the parsed list and answers `Admits(host, port)`.
   `Surl.Protocol.Ssh.UnitLibrary` gains no new project reference; `Surl.Protocol.Abstractions` is already one.
4. **What the server answers** (the channel is the client's, opened after authentication as every channel is):
   - Not forwarding, or destination not admitted: `CHANNEL_OPEN_FAILURE` reason **1** (`SSH_OPEN_ADMINISTRATIVELY_PROHIBITED`),
     description `Administratively prohibited`, language tag empty. The text never names the rule or the list.
   - `OriginConnectionException` of any kind (host not found, not allowed by the connector, refused, unreachable, timed
     out): reason **2** (`SSH_OPEN_CONNECT_FAILED`), description `Connect failed`, never exception text (NFR-019).
   - Already `MaxOpenChannels` (10) channels open: reason **4** (resource shortage), as a session is refused today.
     A forwarded channel counts toward the limit.
   - A `direct-tcpip` request whose type-specific fields are cut short or run on is `DISCONNECT` 2 (protocol error), as a
     malformed `session` open is today.
   - Otherwise `CHANNEL_OPEN_CONFIRMATION` with the window `SshSessionChannel.WindowBytes` (2 097 152) and maximum packet
     `MaxPacketBytes` (32 768), the same as a session channel; the connect has a 10-second timeout from the injected
     `TimeProvider`. Bytes then move both ways as `CHANNEL_DATA` within each side's window with `WINDOW_ADJUST`; the origin
     closing sends `EOF` then `CLOSE`; the client's `EOF` shuts the origin's write side, its `CLOSE` closes the origin.
     The originator address and port (RFC 4254 section 7.2) are read, checked as well formed, and used only in the event.
   - `forwarded-tcpip`, `x11`, global `tcpip-forward` and `streamlocal` stay refused as today: this amendment opens
     `direct-tcpip` only.
5. **Warning.** At start, with the other loosening warnings, from the info level up:
   `surl: warning: --allow-tcp-forwarding: a logged-in SSH client may open TCP connections to loopback` and, for each
   `--tcp-forwarding-destination`, `surl: warning: --tcp-forwarding-destination <destination>: a logged-in SSH client may
   also open TCP connections to <destination>` (for `*`: `to every host and port`). The warning is not repeated per channel. Amended 2026-12-24 (BL-2992): a name's warning
   ends `, but only at an address it resolves to that is loopback or listed too`, because a listed name widens no address
   (decision 3), and the `-v` log says which of the two checks refused an open. The client is told what it was before.
6. **The stand-in answers** (ADR-0210 decision 6):
   - **Store.** None. The forwarded channel is a pipe to whatever listens at the destination; the cross-protocol case is that
     destination being another instance's loopback port (an `Surl.Api` HTTP server behind an `Surl.Api` bastion). Nothing is
     seeded, reset or snapshotted: the allowed list is configuration, fixed at start.
   - **Events.** One exchange per forwarded channel on the instance's one event stream: scheme `ssh`, command
     `direct-tcpip`, target `<host>:<port>`, opened when confirmed, closed with the bytes carried each way and which side
     closed it. A refusal is an exchange too, ending with the reason code and the account, and with no connect. No
     separate recorder.
   - **Faults.** `delay` and `drop` at the command stage (ADR-0141), command `direct-tcpip`, path `<host>:<port>`,
     asked after the allow check and before the connect, so `--fault 'delay;stage=command;command=direct-tcpip;ms=500'`
     holds the open and `drop;stage=command;command=direct-tcpip` ends the session. A chosen `error` answers reason 2
     (`Connect failed`), so a test sees the failure a dead destination gives. The existing `Accept`-stage faults are
     unchanged.
   - **Time and randomness.** The connect timeout and any `delay` use the injected `TimeProvider`; the feature draws
     nothing random.
7. **The three hosts.** `surl`: the two options above, with `OptionArgumentType`s, `ssh` and `security` categories and
   `--aihelp` prose and one example showing the server line and its warning (no curl line, because upstream curl has no
   client). `Surl.Api`: `SurlServerOptions.AllowTcpForwarding` (`bool`) and `SurlServerOptions.TcpForwardingDestinations`
   (`IReadOnlyList<string>`, the same grammar), composed as the options, added and never repurposed. `surl-mcp`:
   `start_server`'s `arguments` takes both options unchanged. `StartServerSafetyCheck` confines the forwarding to loopback
   unless `AllowNonLoopback` is set, as listen URLs are: `--tcp-forwarding-destination` naming anything but loopback is
   refused in `start_server` without it. `--aihelp ssh` explains the option and its reason codes, and `--aihelp security`
   lists the two among the loosenings with their warnings. `SURL_EXTENSIONS=0` does not affect it (ADR-0210 decision 4).
8. **Consequences for the build tasks.** BL-2664 builds decisions 3, 4 and 6 (events, faults); BL-2665 builds decisions 1,
   2, 5 and the composition of decision 3, and its tests cover a listed destination through the second option; BL-2666
   builds decision 7's `Surl.Api` and `surl-mcp` parts, including the safety check; BL-2667 the help.

Alternatives rejected: one option with an optional argument (the grammar has none, and `--allow-tcp-forwarding` would mean
two things); forwarding on whenever `--user` is given (a loosening must be asked for); a free-form regular expression for
destinations (a mistake would open more than meant, and `--proxy-allow-origin` has ranges); reaching the destination with a
`Socket` in the SSH library (breaks the listener rule and in-memory tests).
