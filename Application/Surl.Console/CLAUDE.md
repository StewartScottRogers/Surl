# Surl.Console

The composition root: the `surl` executable (assembly name `surl`), published native
ahead-of-time as a single file. Every object is constructed explicitly here - never
assembly scanning or reflection-based dependency injection, which native AOT forbids.

`dotnet pack` makes a framework-dependent .NET tool package instead, `Surly.Surl.Console` with
the command `surl` (ADR-0191): the csproj turns `PublishAot` off while packing, and `README.md`
here is the package's README. `.github/workflows/release.yml` packs it, installs it and runs
`surl --version`, and on a `v*` tag attaches it to the GitHub release and pushes it to nuget.org.

- `Program.Main` registers Ctrl+C (SIGINT) and SIGTERM to cancel a token and calls
  `Program.RunAsync(args, output, error, cancellationToken)`, the internal entry point the
  in-process conformance tests (`Surl.Conformance.UnitTests`) also call.
- The start compositions named below - `AuthenticationComposition`, `KeytabComposition`,
  `RandomKerberosRandomSource`, `SshHostKeyComposition`, `SshAlgorithmComposition`,
  `ServerTlsComposition` (with `DescribeTlsFileFailure`), `DataDirectoryProbe`,
  `DataDirectoryLock` and `DataDirectoryLockOutcome` - live in `Surl.Composition`
  (`Application/Surl.Composition.UnitLibrary`, ADR-0099 decision 1, BL-613), so `Surl.Api` can
  reuse them; `CommandLineRunner` calls them and writes what they return.
- Which project runs each step of the start (ADR-0099 decision 2, BL-614):

  | Step | Run by |
  | --- | --- |
  | Parse the command line; answer `--help`, `--aihelp`, `--manual`, `--version` and a refused command line | `Surl.Console` (`CommandLineRunner.RunAsync`) |
  | Read `SURL_EXTENSIONS` | `Surl.Console` (`CommandLineRunner`'s constructor), passed as `AreExtensionsTurnedOn` |
  | Option refusals, data directory probe, content file system, listen-URL refusals, authentication and host keys, the shares, message bus configuration and content store, the lock, the service state, the protocol servers, server TLS | `Surl.Composition` (`SurlServerComposition.ComposeAsync`), returning a `SurlStartFailure` or a `ComposedServing` |
  | Open the log streams (23 on failure, releasing the lock by disposing the `ComposedServing`) | `Surl.Console` (`LogStreams`) |
  | Start-up warnings, status lines, the serving engine, bind failures and `(125)` | `Surl.Composition` (`ComposedServing.ServeAsync`, `ListenerStartReporter`), returning a `SurlServingOutcome` |
  | Write every `surl: ` line and return every exit code | `Surl.Console` (`CommandLineRunner.WriteFailure`, `WriteRefusal`) |

  The steps `Surl.Composition` runs are described below as `surl` behaves; `CommandLineRunner`
  builds a `SurlServerCompositionSeams` from its constructor seams and writes what comes back.
  `CommandLineRunner.FormatBindFailure` and `FormatMissingCertificate` forward to
  `SurlServerComposition`'s.
- `CommandLineRunner` parses the command line (`Surl.Cli`), answers `--help`, `--aihelp`
  (`CommandLineOutcome.ShowAiHelp`: `AiHelpText.Answer(parsed.AiHelpTopic)` written by
  `WriteHelp` as `--help`'s answer is, exit 0 at every log level; everything `--aihelp`
  says lives in `Surl.Cli`), `--manual` (`ManualText.Text`) and `--version`; the start
  (through `SurlServerComposition.ComposeAsync`) refuses one whose `--auth` names `gssapi` without `--keytab` with `surl: (2) --auth gssapi needs
  --keytab` (`KeytabComposition.IsGssapiWithoutKeytab`, ADR-0057 decision 1), then an `--ssh-ciphers` or `--ssh-macs`
  name surl cannot offer (`SshAlgorithmComposition.FindRefusal`: `surl: (2) --ssh-ciphers: surl
  does not offer the SSH cipher <name>`, or `<name> needs --allow-weak-ssh-algorithms`, ADR-0066), then
  a `dns` listen URL whose `--dns-transport` choices `DnsTransportComposition.FindRefusal` refuses,
  each with exit 2 before anything else is checked, checks the
  data directory when `--directory` names one
  (`DataDirectoryProbe`, 37 when it cannot be opened), chooses the content file system
  (`ComposeContentFileSystem`: a `DiskContentFileSystem` with `--directory`, a new, empty
  `InMemoryContentFileSystem` without it, ADR-0031 decisions 1 and 4) - every
  scheme a listen URL may name has a registered server, so `ListenUrlParser`'s (1) is the only
  scheme refusal - then refuses a listen URL that requires a certificate and has none (58, the
  `ServerTlsComposition` bullet below) and an `scp` or `sftp` one with neither `--hostkey` nor
  `--throwaway-hostkey` (2, `surl: (2) <url> needs a host key: ...`). Next it composes
  authentication (ADR-0032), reading its start files through the runner's `readStartFile` seam
  (`File.ReadAllBytes` in `surl`), each only when its option is given, in the order named here.
  First comes each `--mailbox-file` (`MailboxComposition.Compose`, 37 or 2). Then, in
  `AuthenticationComposition.Compose`, the `--user-file` and each `--authorized-keys` file,
  37 when one cannot be read and 2
  naming the line when it is malformed (ADR-0051 decision 6); then the `--keytab` file
  (`KeytabComposition.Read`, ADR-0057 decision 1), read by
  `Surl.Kerberos`'s `KerberosKeytab.Read` (37 `Could not read keytab <path>`, 2 `Keytab <path>
  is malformed at byte <offset>` or `holds no key surl can use`), whose keys become a
  `KerberosAcceptor` (one `KerberosReplayCache` per started instance, ADR-0057 amendment 5, the one
  clock and `RandomKerberosRandomSource`) on `AuthenticationSettings.KerberosAcceptor`, `null` without
  `--keytab`, where SASL `GSSAPI` reads it (ADR-0057 decisions 6 and 9) and which the SOCKS5 GSS-API
  login is built over; then the `--user-ldap`
  `bind-password-file` (37 or 2) and `ca-file` (77) (`LdapAccountSourceComposition.Compose`,
  ADR-0149). Once the groups and shared folders are expanded, the `--proxy-user-file` follows
  (`AuthenticationComposition.ComposeProxyPolicy`, ADR-0088 decision 5); then the SSH host keys
  (`SshHostKeyComposition.Compose`, ADR-0051 decision 4): each `--hostkey` file
  parsed by `SshHostKeyFile.Read` (37 unreadable, 2 with the parser's
  refusal or a second key of one type, naming the file), and with `--throwaway-hostkey` an RSA
  3072-bit key made only when an `scp` or `sftp` URL is served; then each `--hostcert` file
  read the same way and parsed by `SshHostCertificate.Read` (37 unreadable, 2 when it is no host
  certificate, certifies no key held, or repeats a certificate type, naming the file, ADR-0051
  Amendment 2) and served for the key it certifies; and last, only with `--control`, the
  `--control-token-file` (`ControlComposition.ReadToken`, 37 or 2). The files read after the
  lock are in `Application/Surl.Composition.UnitLibrary/CLAUDE.md`'s start step table. In that
  policy the `--user` accounts, then the `--user-file`'s, then the mailboxes' go into one
  `AccountBook`; each `--auth` word maps to
  its `AuthenticationMethod`, the SASL mechanism words (`digest-md5`, `cram-md5`, `apop`,
  `plain`, `login`, `oauthbearer`, `xoauth2`, `external`, and `ntlm` for both) included, ADR-0049
  section 3 (the default set without `--auth`), and `ntlmv1` to `NtlmV1`, SMB's alone (ADR-0073
  decision 3); and
  `Surl.Authentication`'s `AuthenticationPolicy` with Negotiate, NTLM, Basic, Bearer, Digest
  and AWS Signature Version 4, and `--allow-anonymous` and `--allow-plaintext-auth` in its
  `AuthenticationSettings`, is handed to the HTTP (`http`, `https`), MQTT (`mqtt`,
  `mqtts`), SMTP (`smtp`, `smtps`), IMAP (`imap`, `imaps`), POP3 (`pop3`, `pop3s`), FTP (`ftp`, `ftps`), LDAP (`ldap`, `ldaps`), RTSP (`rtsp`), SMB (`smb`, `smbs`) and WebSocket (`ws`, `wss`) servers; `Compose` also returns every account's user
  name, the mail store's owners. After authentication come the check that no `protocols=` list
  names a scheme without a login (`SchemeLoginCheck`, 2), the shares and buckets
  (`ContentShareComposition`), the message bus configuration (`MessageBusComposition`) and then
  the content store (`ComposeContentStore`, over that file system with those shares and buckets,
  rooted at the data directory's full path with `--directory` and at
  `InMemoryContentFileSystem.RootPath` without it) and its bucket folders
  (`ContentShareComposition.PrepareBucketFolders`, 37). Then, with `--directory`, it takes the
  data directory's `.surl/lock` (`DataDirectoryLock.Take`, held until serving ends; a
  second surl on the same path gets 124, a `.surl` or lock file that cannot be created 23,
  ADR-0031 decision 7), and the same lock on each writable `--share` path; without `--directory`
  or a writable `--share` there is no lock. Under the lock it loads the service state
  (`LoadServiceStateAsync`) and builds the protocol servers through `Surl.Composition`'s
  `SurlServerComposition.ComposeProtocolServers` (today `HttpProtocolServer` for `http` and, through `ImplicitTlsSchemeServer`,
  `https`, `DictProtocolServer` for `dict`, `FtpProtocolServer` for `ftp` and `ftps` (it declares
  both itself; `AUTH TLS` when a TLS upgrade is available
  (`ServerTlsComposition.IsTlsUpgradeAvailable`: `--cert`, `--self-signed` or TLS-SRP),
  ADR-0052 decision 5), given the content store and the policy, `GopherProtocolServer` for `gopher` and
  `gophers` (it declares both itself, so no `ImplicitTlsSchemeServer` wraps it),
  `MqttProtocolServer` for `mqtt` and `mqtts` (it too declares both itself), whose
  retained messages are kept on the one message bus `Surl.Composition` composes, in
  `<data directory>/.surl/bus/retained` (an older `.surl/mqtt/retained-messages` read when
  that file is missing), loaded after the lock and before any listener binds with
  `--directory` (a file that cannot be read or does not parse ends surl with 37), and in
  memory only without it (ADR-0100 decision 3.7),
  `SmtpProtocolServer` for `smtp` and, through `ImplicitTlsSchemeServer`, `smtps`, given the
  policy as both its authentication policies, `STARTTLS` when a TLS upgrade is available
  (ADR-0053 decision 5) and the one
  `MailboxStore` (`MailStoreRegistration.LoadAsync`: owners the account names, or the anonymous owner under
  `--allow-anonymous`, one message bounded by `--max-filesize`), kept in
  `<data directory>/.surl/mail` and loaded after the retained
  messages, before any listener binds, with `--directory` (a store that cannot be loaded ends
  surl with 37 and `surl: (37) Could not read <file>: <reason>`, ADR-0050 decision 7), and in
  memory only without it,
  `ImapProtocolServer` for `imap` and, through `ImplicitTlsSchemeServer`, `imaps`, given the
  policy as both its authentication policies, `STARTTLS` when a TLS upgrade is available
  (ADR-0055 decision 11) and the same `MailboxStore` instance as the SMTP server, so mail
  delivered over `smtp` is read over `imap` in the same run,
  `Pop3ProtocolServer` for `pop3` and, through `ImplicitTlsSchemeServer`, `pop3s`, given the
  policy as both its authentication policies, `STLS` when a TLS upgrade is available
  (ADR-0056 decision 8) and the same `MailboxStore` instance, so mail delivered over `smtp` is
  retrieved over `pop3` in the same run,
  `LdapProtocolServer` for `ldap` and, through `ImplicitTlsSchemeServer`, `ldaps`, given the policy
  as both its authentication policies and `StartTLS` when a TLS upgrade is available
  (ADR-0072 decision 5), over the directory `LdapDirectoryStoreRegistration.LoadAsync` reads from
  `<data directory>/.surl/ldap/directory.ldif` after the mail store,
  before any listener binds, with `--directory` (a file that cannot be read or is not LDIF the
  directory can hold ends surl with 37 and `surl: (37) Could not read <file>: <reason>`), and over
  an empty directory without it (ADR-0072 decision 1),
  `RtspProtocolServer` for `rtsp` (curl has no `rtsps`), given the content store and the policy,
  each request judged by the HTTP authentication session (ADR-0074 decision 7),
  `SmbProtocolServer` for `smb` and `smbs` (it declares both itself, so no
  `ImplicitTlsSchemeServer` wraps it), given the content store, whose top-level directories are
  its shares, and the policy as its `ISmbAuthenticationPolicy` (ADR-0073 decisions 2, 3 and 6),
  an `SshProtocolServer` each for `scp` and `sftp`, given the host keys, `SshAlgorithmComposition.Compose`'s
  offer for them (`SshAlgorithmOffer.Default`, with decision 2's weak algorithms too under
  `--allow-weak-ssh-algorithms`, its ciphers and MACs narrowed by `--ssh-ciphers` and `--ssh-macs`, ADR-0066), the policy as its `ISshAuthenticationPolicy`, `SshSystemRandomSource` and the
  content store, `SocksProtocolServer` for `socks4`, `socks4a`, `socks5` and `socks5h` (the
  SOCKS entry in `Application/Surl.Composition.UnitLibrary/CLAUDE.md`),
  `TelnetProtocolServer` for `telnet`, `TftpProtocolServer` for `tftp`, over UDP,
  and `WsProtocolServer` for `ws` and, through `ImplicitTlsSchemeServer`, `wss`, given the content
  store, the policy (its upgrades judged by the HTTP authentication session, ADR-0071 decision 3)
  and `--ws-echo`, ADR-0071 decisions 4 and 8), the
  exchange log of the parsed log level and the serving engine, with the connection limits
  (`ComposeConnectionLimits`) the command line's `--max-connections`,
  `--max-connections-per-address`, `--idle-timeout` and `-m`/`--max-time` give, and the FTP
  data connection opener the runner's `createDataConnectionOpener` seam makes from the TLS settings
  (`Surl.Networking`'s `SocketDataConnectionOpener` in `surl`, ADR-0052 decision 9), and serves
  (`ComposedServing.ServeAsync`). `CommandLineRunner` writes ADR-0007 section 5's texts and
  returns its exit codes.
- `CommandLineRunner` hands the parser its `configFiles` seam (ADR-0101 decision 1, BL-644):
  `DiskConfigFileSource` in `surl`, which reads each `-K` file from the disk (at most the bytes the
  parser asks for), `-K -` from standard input, and names a file by its full path, upper-cased
  except on Linux, for the parser's cycle check; a file it cannot open is the parser's `(37)`.
- `LogStreams` opens the log stream (stderr, or `--log-file`, appended, `-` for stdout)
  and the trace file (truncated, `-` for stdout) once TLS is composed and before any
  listener binds, through the runner's `openLogFile` seam (`LogFile.Open` in `surl`); a
  file that cannot be opened ends surl with 23, and so does a trace file with the
  `--log-file` file's full path, ignoring case (ADR-0037). It builds the exchange log of the
  level: `LevelledExchangeLogFactory` up to `-v`, `TraceExchangeLogFactory` at the trace
  level, to the trace file or, with `--log-level trace` alone, the log stream (ADR-0033).
- `CommandLineRunner` applies the level to the `surl: ` failure messages: at `-s` every one is
  hidden but a command-line refusal is not; the exception is an unsupported listen-URL scheme (exit 1), which the parser holds until the line is read and returns as a refusal with `IsSilenced` set at level `none` (BL-1372). `ComposedServing` writes the status lines, the
  startup warnings and the throwaway-certificate lines from the info level up only, so `-s`
  and `-s -S` hide them.
- `ListenerStartReporter`, in `Surl.Composition`, wraps the listener factory: it writes the
  status lines once the last listener, connection or datagram, has bound, hands the bound
  listen URLs to `SurlServingOutputs.AllListenersBound` (`surl` ignores them), and keeps a bind
  failure for the `(45)` or `(6)` message.
- `ServerTlsComposition` builds the server start's `ServerTlsSettings`, at most one for each
  start, when at least one listen URL needs TLS (`NeedsTls`), which is any of these:
  - it requires a certificate: it is TLS from the first byte (`ListenUrl.IsImplicitTls`,
    which `--s3-plaintext`, `--oci-plaintext`, `--az-plaintext` and `--gs-plaintext` set to
    `false` for their scheme); its scheme is in `UpgradeRequiredSchemes` (`natss`,
    `webtransport`); it is `coaps` with no `-u` account and no `--user-file`; or it is
    `xmpp` with neither `--allow-plaintext-auth` nor `--allow-anonymous`;
  - its scheme is in `UpgradableSchemes` (`amqp1`, `ftp`, `imap`, `ldap`, `pop3`, `smtp`,
    `xmpp`) and a TLS upgrade is available (`IsTlsUpgradeAvailable`: `--cert`,
    `--self-signed` or TLS-SRP);
  - it is `coaps` and `--cert` or `--self-signed` is given.

  Without TLS-SRP the settings hold the `--cert`/`--key` certificate or, with
  `--self-signed`, a throwaway one, the `--cacert` trust anchors and the accepted TLS
  versions. Under TLS-SRP (`SurlCommandLine.ServesTlsSrp`) they are
  `ServerTlsSettings.ForTlsSrp` over `TlsSrpAccountsComposition`'s accounts, with the
  `--cert` or throwaway certificate only when one of those options is given. A start where
  no listen URL needs TLS reads no server TLS or TLS-SRP file and makes no certificate. A
  listen URL that requires a certificate, with neither `--cert` nor `--self-signed`, ends
  surl with 58 (`FindListenUrlWithoutCertificate`, ADR-0032 section 10); under TLS-SRP only
  what TLS-SRP does not secure does: a `webtransport` one, a DNS over QUIC one
  (`--dns-transport quic`), or a `coaps` one with no account. With `--cert` or
  `--self-signed`, those listeners serve that certificate under TLS-SRP as without it
  (ADR-0122 Amendment 5). A `--cert`, `--key` or `--cacert` file that cannot
  be used ends surl with 58, 2 or 77 (ADR-0020), a TLS-SRP file that cannot be read or
  parsed with 37, and a TLS-SRP user given twice with 2. A `coaps` listen
  URL whose certificate has a key DTLS cannot use for signing also ends surl with 58
  (`CoapsDtlsCertificate`; under TLS-SRP its RSA-only check refuses such a key first).
  Each of these comes before any listener binds.
- Once the log streams are open, `ComposedServing.WriteStartUpLines`, in `Surl.Composition`,
  writes the startup warnings and notes to the log stream, unstamped: warnings from the info
  level up, notes from the verbose level up. With `--control` it runs only after the control
  listener has bound. It calls these writers, in this order:
  1. `AuthenticationComposition.WriteLooseningWarnings`: the `--allow-anonymous`,
     `--allow-plaintext-auth`, `--user-ldap` `;plaintext`, `--auth`, `--proxy-auth`,
     `--s3-plaintext`, `--oci-plaintext`, `--az-plaintext` and `--gs-plaintext` lines, in
     that order, each when its option is given (ADR-0032 section 9);
  2. `ProxyComposition.WriteLooseningWarning`: `--proxy-allow-origin '*'`;
  3. `FaultPlanComposition.WriteWarning`: one line counting the rules when any `--fault` is
     given;
  4. `ControlComposition.WriteWarning`, with `--control` only: names the bound control URL;
  5. `ContentShareComposition.WriteWarnings`: each share granting `@everyone`;
  6. `MessageBusComposition.WriteWarnings`: each topic filter granting `@everyone`;
  7. `MailboxComposition.WriteWarnings`: each `--mail-catch-all`;
  8. `ReadableByOthersWarning.WriteForFilesThatMayHoldPasswords`: each `-K` file (never
     `-`), then the `--user-file`, whose Unix mode lets group or others read it;
  9. `KeytabComposition.WriteStartLines`: `surl: warning: --keytab: skipped the <enctype
     name> key of <principal>` for each keytab entry of an enctype surl does not accept, and
     `surl: warning: --keytab is unused: --auth accepts neither negotiate nor gssapi` when
     `--auth` accepts neither word and no listen URL, positional or from `-x`/`--proxy`, has
     the scheme `socks5` or `socks5h`, whose SOCKS5 GSS-API login reads the keytab
     (ADR-0057 amendment 3), never a key byte;
  10. `ComposedServing`'s own `WriteThrowawayCertificateLines`, when a throwaway certificate
      was made: the `--self-signed` warning, and the note `* Serving a throwaway
      certificate, SHA-256 <fingerprint>` (ADR-0032 section 9, ADR-0033 section 7);
  11. `ServerTlsComposition.WriteStartLines`: a note for each `--srp-groups` group outside
      RFC 5054 Appendix A;
  12. `SshHostKeyComposition.WriteStartLines`: the `--throwaway-hostkey` warning (with the
      key's `--hostpubsha256` value) when the key was made, then `surl: warning:
      --allow-weak-ssh-algorithms: SHA-1, MD5, CBC, RC4, 3DES and 1024-bit Diffie-Hellman
      SSH algorithms are offered` whenever that option is given, then, when an `scp` or
      `sftp` URL is served, the note `* Serving SSH host key <key type>, --hostpubsha256
      <base64> --hostpubmd5 <hex>` per key (ADR-0051 decisions 8 and 11);
  13. `LdapAccountSourceComposition.WriteStartLine`: the `--user-ldap` `Account source:`
      note, after which `DirectoryNoteSink.Attach` gives the log to the per-login notes;
  14. `AccountGroupExpansion.WriteStartLines`: the group notes;
  15. `MailboxComposition.WriteStartLines`: the mail domain, mailbox and shared folder
      notes;
  16. `ContentShareComposition.WriteStartLines`: the share and bucket notes;
  17. `MessageBusComposition.WriteStartLines`: the topic, queue, topic map and topic access
      notes.
- `Program.RunAsync` serves through `Surl.Networking`'s `SocketListenerFactory`, created
  with those TLS settings: TCP connection listeners and UDP datagram listeners.
- Extended protocol servers (ADR-0083 decisions 6 to 8): `ExtendedProtocolServers.Compose`, in `Surl.Composition`, is
  the one place they are built: one server for each `ProtocolServerRegistration` in
  `ExtendedProtocolServers.Registrations`, in that order, which is where a
  `Surl.Extended.Protocol.*` server joins (composition notes on the servers are in
  `Application/Surl.Composition.UnitLibrary/CLAUDE.md`). It is given an
  `ExtendedProtocolServerServices`, which wraps the start's whole `ComposedProtocolServices`,
  the same the original servers are built from. The
  switch `SURL_EXTENSIONS` is read once, when `CommandLineRunner` is constructed (the host reads
  it and passes it to `Surl.Composition`, ADR-0099 decision 2), through its
  `IEnvironmentVariableReader` seam (`ProcessEnvironmentVariableReader` in `surl`,
  `FakeEnvironmentVariableReader` in tests); `0` turns them off, anything else leaves them on.
  While on, `ComposeExtendedSchemes` lists their schemes, which `CommandLineParser.Parse` accepts
  at `Surl.Cli`'s `ExtendedSchemeDefaultPorts` and which `--version` lists on an `Extended:` line
  after `Protocols:`; the servers are served after the original ones. While off, the runner's
  `composeExtendedProtocolServers` seam is never called, so their schemes get the unknown-scheme
  `(1)` refusal.
- `mcp+stdio:` (ADR-0111 decision 5, BL-979): `CommandLineRunner.ServeAsync` hands a command line whose listen URL is
  `mcp+stdio` to `Surl.Composition`'s `McpStdioComposition` (refusal first, then the session) over the runner's
  `openStandardInput` and `openStandardOutput` seams (`Console.OpenStandardInput`/`OpenStandardOutput` in `surl`,
  in-memory streams in tests). The `output` writer is never used, so standard output holds only MCP messages; the log
  goes to `error`. It exits `Ok` when the input ends, or `37` with the `surl: ` line, serving nothing, when an owner or
  link records file under `--directory` cannot be loaded (BL-3206; `CommandLineRunnerMcpStdioTests`). The runner's
  `canOpenDataDirectory` and `takeDataDirectoryLock` seams go to the session, so it refuses a `--directory` that cannot
  be opened (37) or that another surl holds (124, 23), and holds the lock until it ends (BL-3218).
- `CommandLineRunner.ComposeRegisteredSchemes` (over `SurlServerComposition.ComposeRegisteredSchemes`) lists every registered original server's schemes, the
  `--version` `Protocols:` line's source. `CommandLineRunnerAiHelpTests`
  (`Application/Surl.Console.UnitTests/CommandLineRunnerAiHelpTests.cs`, ADR-0046 decision 9) is the
  `--aihelp` check only this project can make, because only it knows what is registered:
  `RegisteredSchemes_AreEachClaimedByExactlyOneProtocolTopic` fails when a registered scheme
  has no `AiHelpTopics.All` protocol topic or has two, `ProtocolTopics_ClaimOnlyRegisteredSchemes`
  when a topic names an unregistered scheme, and
  `RunAsync_EveryAiHelpExample_WritesWhatTheExampleShows` when an `AiHelpExamples.All`
  entry's stdout, stderr or exit code differs from what `RunAsync` writes with
  `FakeListenerFactory`. So registering a server in `Surl.Composition`'s `ComposeProtocolServers` means adding,
  in `Surl.Cli` and in the same change, its `HelpCategories` row with its schemes, its
  `AiHelpProse.TopicAbout` paragraphs and its `AiHelpExamples` entry.

Keep this project thin: parsing belongs in `Surl.Cli`, serving in `Surl.Core`, each
protocol in its own library. Code here is wiring, tested in `Surl.Console.UnitTests`
with a fake listener factory. Tests that use only loopback or Unix sockets
(`CommandLineRunnerProxyTests`, `CommandLineRunnerSocksTests`,
`CommandLineRunnerUnixSocketTests`) or a file the test owns (`LogFileTests`) are fast tests
with no category (`.claude/rules/testing.md` holds the rule). The tests that read or write a
file straight in the shared temp folder, or run the real `Program`, are
`[TestCategory("Integration")]`: `CommandLineRunnerAuthenticationTests` (`--user-file`),
`CommandLineRunnerConfigFileTests` (`-K`) and `ProgramTests` (a served directory).
