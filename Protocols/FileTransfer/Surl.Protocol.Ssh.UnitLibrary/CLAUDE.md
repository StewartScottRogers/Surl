# Surl.Protocol.Ssh.UnitLibrary

Phase 2. The SSH server for upstream curl's `scp://` and `sftp://` requests: the transport,
host keys and user authentication as
[ADR-0051](../../../Documentation/Planning/Decisions/ADR-0051-the-ssh-transport-host-keys-and-user-authentication.md)
decides (amended by
[ADR-0058](../../../Documentation/Planning/Decisions/ADR-0058-the-ssh-key-exchange-and-host-key-reading-choices-adr-0051-left-open.md),
[ADR-0060](../../../Documentation/Planning/Decisions/ADR-0060-messages-before-the-clients-kexinit-in-a-server-started-ssh-re-exchange.md)
and
[ADR-0061](../../../Documentation/Planning/Decisions/ADR-0061-blowfish-cast-128-and-ripemd-160-for-curls-openssl-builds.md)),
and SCP and SFTP as
[ADR-0054](../../../Documentation/Planning/Decisions/ADR-0054-how-the-ssh-server-answers-upstream-curls-scp-and-sftp-requests.md)
decides.
[ADR-0062](../../../Documentation/Planning/Decisions/ADR-0062-surl-keeps-ks-canonical-mpint-though-libssh2-1-11-1-on-wincng-fails-1-exchange-in-256.md)
records why the exchange hash keeps K's canonical `mpint`. Terms (host key, algorithm offer,
weak SSH algorithm, strict key exchange, key re-exchange, session channel, SCP command, SFTP
subsystem) are the glossary's, section "SSH, SCP and SFTP".

**URL schemes answered:** `scp`, `sftp` - one server for both.

## What it holds

- **The transport** (`SshProtocolServer`, `SshTransportHandshake`, `SshPacketReader`,
  `SshPacketWriter`): identification lines, `KEXINIT` and negotiation against
  `SshAlgorithmOffer`, strict key exchange, the key exchange methods (`SshCurve25519KeyExchange`,
  `SshEcdhKeyExchange`, `SshFiniteFieldKeyExchange`, `SshGroupExchangeKeyExchange`), `NEWKEYS`,
  packet protection (`SshChaCha20Poly1305Protection`, `SshAesGcmProtection`,
  `SshCipherAndMacProtection` over `SshAesCtr`, `SshCbc`, `SshBlockCbc`, `SshArcfour` and
  `SshHmac`), zlib compression, and key re-exchange (`SshReExchangeLimits`). A close with a
  `DISCONNECT` has one second from the violation (`SshCloseDeadline`, ADR-0006 section 5 and
  amendment 3), the wait for the channel handlers included.
- **Host keys** (`SshHostKey`, `SshHostKeySet`, `SshHostKeyFile`): RSA, ECDSA, Ed25519 and DSA
  keys, read from OpenSSH (encrypted ones too), PKCS #8, PKCS #1 and SEC 1 files, each refusal
  typed as an `SshHostKeyRefusal`. Reading the files (and the `--hostcert` files) is
  `Surl.Composition`'s (`SshHostKeyComposition`), from disk unless the host gives another reader.
- **User authentication** (`SshUserAuthentication`, `SshUserKeySignature`): `none`, `password`,
  `keyboard-interactive` and `publickey`, each credential judged by `ISshAuthenticationPolicy`.
- **The connection protocol** (`SshConnectionProtocol`, `SshSessionChannel`): session channels,
  an `exec` of an SCP command (`SshScpCommand`) handed to `ScpDownloadHandler` (`-f`) or
  `ScpUploadHandler` (`-t`; with `-r` a tree, ADR-0199), and the `sftp` subsystem to `SftpSession`, all serving the
  content store through `SshContentChannelHandlers` and `SshContentPath`.
- **Peer links** (`SftpSession.Links.cs`;
  [ADR-0242](../../../Documentation/Planning/Decisions/ADR-0242-links-a-peer-makes-are-kept-in-the-content-store.md)):
  with `--allow-peer-links` (and, to make one, `--allow-uploads`) `SYMLINK`, target first, makes
  a record in the content store, never a link on the host; `LSTAT` and `READDIR` report it,
  `READLINK` answers its virtual target, `REMOVE` and `RENAME` act on the link, and every other
  request follows it. The store judges the target and follows it; nothing here does.
- **Owners** (ADR-0241 decisions 2 and 3): `SETSTAT` and `FSETSTAT` with `UIDGID` (curl's `chown`
  and `chgrp`; `--allow-uploads`) set the content store's own owner and group (`ContentStore.SetOwner`),
  on a write handle at its `CLOSE`. `ATTRS` carry `UIDGID` when either is not 0, and `longname` shows
  each non-zero ID in place of `surl`. Nothing reads or changes the host's ownership.
- **`statvfs`** (`SftpSession.Statvfs.cs`;
  [ADR-0241](../../../Documentation/Planning/Decisions/ADR-0241-statvfs-ownership-and-site-chmod-without-exposing-the-host.md)
  decision 1): `EXTENDED` `statvfs@openssh.com` for a path that is there, and
  `fstatvfs@openssh.com` for an open handle, are answered `SSH_FXP_EXTENDED_REPLY` with fixed
  figures; only the read-only bit varies, from `ContentStore.PermitsWrites`. Nothing asks the host
  about its disks, and nothing should. `VERSION` advertises both, version `2`; every other
  extension is `OP_UNSUPPORTED`.
- **`direct-tcpip` channels** (`SshConnectionProtocol.Forwarding.cs`, `SshForwardedChannelRun`,
  `SshForwardingRule`, `SshTcpForwarding`; ADR-0051 Amendment 3, BL-2664): when the server is given an
  `SshTcpForwarding` (a rule and an `IOriginConnector`), a `direct-tcpip` open to an admitted
  destination is confirmed and relayed both ways within the windows; not admitted is open-failure
  reason 1, a failed connect or a chosen `error` fault reason 2, past ten channels reason 4, a
  malformed open `DISCONNECT` 2. `delay`/`drop`/`error` faults ask at the command stage (scheme `ssh`,
  command `direct-tcpip`, path `<host>:<port>`) after the allow check and before the connect. Each
  open, close and refusal is an `SshForwardedChannelEvent` (a record of `Surl.Protocol.Abstractions`, so the hosts can name its kind, BL-2802). Without an `SshTcpForwarding` every
  `direct-tcpip` is refused with reason 1. The allow and room checks answer on the message loop; the
  fault and the connect run off it (BL-2794, RFC 4254 section 7.2), so one slow open never stalls the
  connection's other channels. A pending open holds a place toward the ten, and the channel number is
  taken when it is confirmed. The option and the hosts are BL-2665 and BL-2666.
- **Chosen-error faults** (`SshCommandFaults`, ADR-0135): each SFTP request and SCP command asks
  `ExchangeContext.Faults` at the `Command` stage before the content store, and a matching `error`
  rule is answered `SSH_FXP_STATUS` with its code and text (SFTP) or byte 1, its line and LF (SCP),
  publishing `FaultAppliedEvent`. A `delay` rule holds the answer on the exchange's clock with the
  idle clock paused; a `drop` rule aborts the connection (`ISshChannelDataStream.Connection`), ending an SFTP
  session or an SCP command with no answer (BL-909, ADR-0135 amendment 1, through `CommandStageFaults`); a reply
  that does not fit is noted and not applied.
- **The weak algorithms** of ADR-0051 decision 2 and ADR-0061, offered only when
  `SshAlgorithmOffer.Default` is given `allowWeakAlgorithms`, as `Surl.Composition`'s
  `SshAlgorithmComposition` does under `--allow-weak-ssh-algorithms`.
  `SshAlgorithmOffer.Narrowed` narrows an offer's ciphers and MACs
  to the names given, in the order given (`--ssh-ciphers`, `--ssh-macs`, ADR-0066).
- **Host certificates** (`SshHostCertificate`, `SshCertifiedHostKey`): the OpenSSH
  `*-cert.pub` host certificates of `--hostcert`, each refusal typed as an
  `SshHostCertificateRefusal`. `SshHostKeySet` serves each under its certificate algorithms
  (`<algorithm>-cert-v01@openssh.com`), which the offer lists just before the key's own
  (ADR-0051 decision 2 and Amendment 2).

## References

`Surl.Protocol.Abstractions.UnitLibrary`, `Surl.Content.UnitLibrary`, and the hand-built
primitive libraries, each in ADR-0002 decision 3's table as a later ADR amended it:

| Library | For | ADR |
| --- | --- | --- |
| `Surl.Cryptography.Curve25519.UnitLibrary` | X25519, for `curve25519-sha256` | ADR-0048 |
| `Surl.Cryptography.Ed25519.UnitLibrary` | `ssh-ed25519` host and user keys | ADR-0048 |
| `Surl.Cryptography.Dsa.UnitLibrary` | `ssh-dss` host and user keys (weak) | ADR-0235 |
| `Surl.Cryptography.ChaCha20.UnitLibrary`, `Surl.Cryptography.Poly1305.UnitLibrary` | `chacha20-poly1305@openssh.com` | ADR-0048 |
| `Surl.Cryptography.Rc4.UnitLibrary` | `arcfour`, `arcfour128` (weak) | ADR-0051 decision 3 |
| `Surl.Cryptography.BcryptPbkdf.UnitLibrary` | encrypted `openssh-key-v1` host keys | ADR-0051 decision 3 |
| `Surl.Cryptography.Blowfish.UnitLibrary`, `Surl.Cryptography.Cast128.UnitLibrary` | `blowfish-cbc`, `cast128-cbc` (weak) | ADR-0061 |
| `Surl.Cryptography.Ripemd160.UnitLibrary` | `hmac-ripemd160`, `hmac-ripemd160@openssh.com` (weak) | ADR-0061 |

Everything else it needs (SHA-2, HMAC, AES, AES-GCM, ECDH, ECDSA, RSA, `BigInteger`, zlib, and
for the weak algorithms SHA-1, MD5 and triple DES) comes from the base class library; the base
class library's DSA types only read and hold a `--hostkey` DSA key, never sign or verify. How
a primitive composes into SSH - CBC chaining, key derivation, the packet format - stays here
(ADR-0048 decision 3).

## Rules

Reference nothing beyond the list above without an ADR that adds the library to ADR-0002
decision 3's table. Referencing another protocol server is a build break, and
`Surl.Protocol.Abstractions.UnitTests` fails if one appears.

Never construct a `Socket`, `TcpListener`, `UdpClient`, `SslStream` or `HttpListener`
here. The server receives its transport from the listener seam in
`Surl.Protocol.Abstractions`, so the tests in the matching `.UnitTests` project can drive
it with request bytes measured from pinned upstream curl, with no network.

Expected bytes come from a build pinned in `UpstreamCurlBuilds.json`, measured with
`Record-CurlExchange.ps1`, and never from the Curl port (ADR-0003). Pinned upstream curl's
proof against a live `surl` lives in `Surl.Conformance.UnitTests`
(`UpstreamCurlLogsInToSurlOverSshTests`, `UpstreamCurlOffersSshAlgorithmsTests`,
`UpstreamCurlTransfersFilesWithSurlOverScpTests`, `UpstreamCurlTransfersFilesWithSurlOverSftpTests`).
