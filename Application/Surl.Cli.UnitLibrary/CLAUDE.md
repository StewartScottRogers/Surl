# Surl.Cli.UnitLibrary

Surl's command line: the option table, argument parsing, the help, the AI help and the
manual, and the mapping from a bad command line to a `SurlExitCode`. `surl [options] <url>`
names what to listen on, the way `curl [options] <url>` names what to fetch. An option
keeps curl's name and meaning wherever a server-side meaning exists (`--cert`, `--key`,
`--cacert`, `-u`, `-v`, `-s`, `-S`, `--trace`, `--trace-ascii`, `--trace-time`); the table
is ADR-0007's, with the rows ADR-0010, ADR-0031, ADR-0032, ADR-0033, ADR-0034 and ADR-0046
add. It references
`Surl.Cookies.UnitLibrary` (for `CookieDefinitionReader` and `CookieDefinition`),
`Surl.Core.UnitLibrary`, `Surl.Output.UnitLibrary` (for `LogLevel` and `TraceDumpLayout`)
and `Surl.Protocol.Abstractions.UnitLibrary`.

- `CommandLineOptions` is the one option table: every `CommandLineOption` row carries its
  `OptionHelp` (argument name, description, `HelpCategories`, short-list flag, default and,
  for a loosening option and `--mqtt-hold-subscription`, its `Explanation`), so an option cannot be added without its help.
  `CommandLineParser.Parse` reads a whole command line by it, left to right, into a
  `CommandLineParseResult`: `Serve` with a `SurlCommandLine`, `ShowHelp` with its
  `HelpSubject`, `ShowAiHelp` with its `AiHelpTopic`, `ShowManual`, `ShowVersion`, or `Refused` with a `CommandLineFailure`.
  `ListenUrlParser` reads each listen URL; `OptionArgumentReader` reads each argument kind.
  `SchemeDefaultPorts` is upstream curl's port per scheme and stays so; the overloads taking
  `extendedSchemes` also accept each scheme a registered extended server claims at its
  `ExtendedSchemeDefaultPorts` row (ADR-0083 decision 7), consulted only after upstream curl's
  table, and `VersionText.Compose` (`Surl.Cli.Help`) then adds an `Extended:` line. The `extended` `--aihelp`
  topic sits beside `exit-codes` and `listen-urls`.
- Accounts and loosening options (ADR-0032 section 1): each `-u`/`--user` adds a
  `CommandLineAccount` to `SurlCommandLine.Accounts`, split at the first `:`; a refusal
  of one never echoes its value (`CommandLineOption.ArgumentHoldsSecret`), and a user name
  given twice is refused after the whole line is read. `--user-file` is kept as a path
  (`SurlCommandLine.UserFile`) and read at start by `Surl.Composition`'s `AuthenticationComposition`,
  and so is `--keytab` (`SurlCommandLine.KeytabFile`, ADR-0057 decision 1: categories `auth`, `ldap`
  and `socks`, not negatable), read by its `KeytabComposition`; both read through the file-reading function the host
  passes in as `SurlServerCompositionSeams.ReadStartFile` (`Surl.Console`'s `CommandLineRunner` hands
  on its `readStartFile` seam; without one the disk is read). `--allow-anonymous`,
  `--allow-plaintext-auth`, `--auth <methods>` (`GivenAuthenticationMethods`, matched
  case-insensitively, in ADR-0032 section 3's order) and `--self-signed` are parsed here;
  `--self-signed` with `--cert` is refused.
- Encrypted Client Hello options (ADR-0240 decision 1, BL-3105): each `--ech-key <file>` adds a path to
  `EchKeyFiles`; `--throwaway-ech-key <public-name>` sets `ThrowawayEchKeyPublicName`, a repeat replacing it,
  read by `OptionArgumentReader.ReadEchPublicName`. `EchCombination` refuses both together, then either with
  TLS-SRP, then either with `--tls-max` below 1.3. `Surl.Composition`'s `EchKeyComposition` reads the files or
  makes the key (BL-3106), and `Surl.Mcp`'s `CommandLinePathMembers` confines the files.
- `--allow-peer-links` (ADR-0242 decision 1, BL-3116): a negatable flag, categories `security` and `ssh`, off by
  default, that sets `SurlCommandLine.AllowPeerLinks`. `Surl.Composition` puts it on the content store and writes the
  ADR's warning (BL-3117); the SSH server makes one on SFTP `SYMLINK` (BL-3115).
- `--haproxy-protocol` (ADR-0239 decision 1, BL-3122): a negatable flag, categories `security` and `testing`, off by
  default, with an `Explanation`, that sets `SurlCommandLine.HaproxyProtocol`. Nothing acts on it yet (BL-3098 composes
  it and writes the ADR's warning), and the help, AI help and manual say so.
- Proxy configuration (ADR-0088 decision 7 and Amendment 5, BL-1002): `SurlCommandLine.ProxyListenUrls`,
  `ProxyAccounts`, `ProxyUserFile` and `ProxyAllowedOrigins`, with their readers:
  `ListenUrlParser.ParseProxy` (`http`, `https`, `socks4`, `socks4a`, `socks5` or `socks5h` only;
  `ProxyDefaultPorts` 443 for `https` and 1080 for each of the other five, the SOCKS schemes by ADR-0121
  decision 5; `ListenUrl.IsProxy` set; any other scheme `UnsupportedProtocol`), `OptionArgumentReader.ProxyListenUrlText`, `ReadAccount` and
  `ReadPath` reused for `-U` and `--proxy-user-file`, and `ReadProxyAllowedOrigin` / `AllowedOrigin` reading
  `*` or a strict `address[/prefix]` into a `ProxyAllowedOrigin`. Their option rows in `CommandLineOptions`
  are `-x`/`--proxy` (category `proxy`), `-U`/`--proxy-user` (`ArgumentHoldsSecret`) and `--proxy-user-file`
  (each `auth`, `proxy` and `socks`), and `--proxy-allow-origin` (`proxy`, `security` and `socks`) (BL-1004).
  The `socks` category also holds `--keytab`, which SOCKS5 GSS-API reads, and `--head-timeout`, which bounds the
  SOCKS handshake and the origin's connect (BL-1920), and not `--proxy-auth`, which the SOCKS server never
  applies (BL-1915). Elsewhere a connection's first head has one clock that starts when surl begins to serve it and covers an implicit-TLS handshake, and each later head the whole timeout (ADR-0006 Amendment 6).
  `--proxy-auth <methods>` (BL-1040, ADR-0088 Amendment 8) reads `--auth`'s words into
  `GivenProxyAuthenticationMethods`, apart from `--auth`; `AcceptedProxyAuthenticationMethods` defaults to
  `digest`, `basic`.
- SSH server options (ADR-0051 decisions 4 to 6): `--hostkey` and `--hostcert` each add a path
  to `HostKeyFiles` and `HostCertificateFiles`; `--authorized-keys <user:file>` adds a
  `CommandLineAuthorizedKeys` to `AuthorizedKeys`, split at the first `:`, a user given twice
  refused after the whole line is read; `--throwaway-hostkey` (`ThrowawayHostKey`) with
  `--hostkey` is refused; `--allow-weak-ssh-algorithms` sets `AllowWeakSshAlgorithms`;
  `--ssh-ciphers` and `--ssh-macs` set `SshCiphers` and `SshMacs` to their comma-separated names,
  kept as given (`OptionArgumentReader.SshAlgorithmNames`, ADR-0066), which `Surl.Composition`'s
  `SshAlgorithmComposition.FindRefusal` checks at start. `--pass`
  without `--cert` is accepted when a `--hostkey` is given. Each is in the `ssh` help category
  (`SSH protocol`, schemes `scp` and `sftp`, ADR-0051 decision 12), with every option the SSH
  server reads. `Surl.Composition` reads the files, through the same `ReadStartFile` seam
  (`SshHostKeyComposition` each `--hostkey` and `--hostcert` file, `AuthenticationComposition` each
  `--authorized-keys` file), and serves every one of these options, `--hostcert` included (BL-222).
- Layer-2 items (ADR-0101 decisions 3, 5 rows 10 to 13, and 6): `ConfigurationItemReader.Read`
  reads one item option argument by its `ConfigurationItemShape` (Argument column, separator,
  `ConfigurationItemValueKind` after it, its own keys and flags as `ConfigurationItemAttributeKind`,
  and a grant's access words) into a `ConfigurationItem`: split at every `;`, the head at the
  first separator, a grant at its last `:`, lists at `,`, then each field percent-decoded.
  Unknown keys and flags are refused, and no refusal holds a value. Members read as
  `ConfiguredMember` (`@name` is a group) and grants as `ConfiguredGrant`. `ConfigurationItemShape.Reading`
  is the `OptionArgumentReading<ConfigurationItem>` an option row takes; its `OptionArgumentType.Item`
  is named by the shape, its allowed values ending in `OptionArgumentType.ItemSyntax`.
  `MaxOccurrences` and `GivenTooOften` are for the parser that counts each option across the
  line and every config file.
- `--group <name>=<member>,...` (category `auth`, ADR-0101 decision 4, BL-646) is the first item
  option: `ConfiguredGroupReader` reads it by its `Shape` into a `ConfiguredGroup` (refusing a
  member twice in one list, `ConfiguredMember.AsWritten` naming it), each adds to
  `SurlCommandLine.Groups`, a group name given twice is refused after the whole line is read, and
  the 10001st `--group` is refused (`GivenTooOften`). Whether members name accounts or groups,
  cycles and the reserved `everyone` are checked at start by `Surl.Composition`'s
  `AccountGroupExpansion`. The other option rows that read their argument by a `ConfigurationItemShape` are
  `--user-ldap`, `--mailbox`, `--mail-alias`, `--mail-catch-all`, `--shared-folder`, `--share`,
  `--share-access`, `--bucket`, `--topic`, `--queue`, `--topic-map`, `--topic-access` and `--fault`.
- `--user-ldap <ldap-url>[;bind-dn=...][;bind-password-file=...][;ca-file=...][;timeout=...][;protocols=...][;plaintext]`
  (category `auth`, ADR-0149 decisions 3 and 7, BL-673): `ConfiguredLdapAccountSourceReader` reads it by its
  `Shape` (the URL is the head, no separator) into `SurlCommandLine.UserLdap`, a `ConfiguredLdapAccountSource`;
  it refuses a non-`ldap://`/`ldaps://` head, `bind-dn` without `bind-password-file` or the reverse, a
  `timeout` outside 1 to 60 and `plaintext` on `ldaps://`; the parser refuses a second one and a `protocols=`
  scheme no registered server speaks. `ArgumentHoldsSecret` keeps a password in the URL out of every refusal.
  The URL's structure is `Surl.Composition`'s to check.
- Content items (ADR-0101 decision 4, ADR-0102 decision 2; BL-987): `ConfiguredShareReader`
  (`<name>=<path>[;readonly][;protocols=...]`, schemes checked by
  `ConfiguredMailboxReader.CheckProtocols`, TLS twins not added), `ConfiguredShareAccessReader`
  (`<share>=<member>:<r|rw>,...`, a member twice refused) and `ConfiguredBucketReader`
  (`<name>=<path>`) read into `SurlCommandLine.Shares`, `ShareAccess` and `Buckets`.
  `ConfiguredContentConflicts.Find` holds the whole-line checks (a share, bucket or access share
  twice, a bucket named as a share, an access naming no share). BL-989 added the rows `--share` and
  `--share-access` (category `content`) and `--bucket` (`content` and `s3`); the parser counts each like
  `--group` and calls `Find` from `RefuseContentCombination` once the line is read; `Surl.Composition`'s
  `ContentShareComposition` composes them (BL-988).
- Messaging items (ADR-0101 decision 4, ADR-0102 decision 3; BL-990): `ConfiguredTopicReader`
  (`<filter>[;retain][;qos=<0|1|2>]`, `qos` exactly `0`, `1` or `2` else `is badly used here`),
  `ConfiguredQueueReader` (`<name>[;durable]`), `ConfiguredTopicMapReader`
  (`<scheme>:<name>=<scheme>:<name>`, each decoded side split at its first `:`, the scheme lower-cased
  and checked by `ConfiguredMailboxReader.IsAnySurlScheme`) and `ConfiguredTopicAccessReader`
  (`<filter>=<member>:<pub|sub|pubsub>,...`, a member twice refused) read into
  `SurlCommandLine.Topics`, `Queues`, `TopicMaps` and `TopicAccess`. `ConfiguredMessagingConflicts.Find`
  holds the whole-line checks (a topic, queue, map source or access filter given twice).
  BL-992 added the four option rows (category `messages`, which owns the `messages` `--aihelp` topic and the
  manual's TOPICS AND QUEUES section), counts each like `--group` and calls `Find` once the line is read;
  `Surl.Composition` composes them (BL-991).
- Mail items beyond the mailbox (ADR-0101 decision 4, ADR-0102 decisions 1.3, 1.4 and 1.6; BL-993):
  `ConfiguredMailAliasReader` (`<address>=<address>,...`, each address one `MailDomainNames.ReadAddress`
  accepts, a target twice refused), `ConfiguredMailCatchAllReader` (`<domain>=<address>`) and
  `ConfiguredSharedFolderReader` (`<name>=<member>,...`, the name a mailbox name by `CheckFolderName` - at
  most 1024 UTF-8 bytes - and never `INBOX`, a member twice refused) read into `SurlCommandLine.MailAliases`,
  `MailCatchAlls` and `SharedFolders`, each record holding what was written, decoded.
  `ConfiguredMailboxReader.Read` (`Shape`) is the one `--mailbox` reader; besides the address and password it
  reads `quota=<bytes>` (at least one byte) and `folders=<name>,...` into `ConfiguredMailbox.QuotaBytes` and
  `Folders`, and `MailboxFileReader` reads `quota` and `folders` columns too (an
  empty field means the key was not given). `ConfiguredMailConflicts.Find` holds the whole-line checks (an
  alias, catch-all domain or shared folder twice; an alias or catch-all domain with no `--mail-domain` or
  outside every one; an alias that is also a mailbox). BL-995 added the rows `--mail-alias`,
  `--mail-catch-all` and `--shared-folder` (category `mail`), counts each like `--group` and calls `Find` from
  `RefuseMailCombination`; `Surl.Composition` composes them (BL-994).
- Mail options (ADR-0101 decisions 4, 5 and 7, ADR-0102 decision 1; BL-883), category `mail`:
  `--mail-domain <domain>` (`MailDomainNames.Reading`, kept as written in `MailDomains`),
  `--mailbox <address>:<password>[;protocols=...]` (`ConfiguredMailboxReader.Reading`, the address
  normalised, `ArgumentHoldsSecret`) and `--mailbox-file <file>` (a path in `MailboxFiles`, read at
  start by `Surl.Composition`). Each is counted like `--group`; a `protocols=` scheme no registered
  server claims is refused as read; once the whole line is read `RefuseMailCombination` refuses a
  domain or a mailbox given twice, then a mailbox outside every domain, with none, or equal to a
  `--user` name, each naming the domain or address as written.
- Config files (ADR-0101 decisions 1, 2, 5 rows 1 to 9, and 6; BL-644): `-K`/`--config <file>`
  (category `surl`) reads a file in curl's config-file syntax in place, through the
  `IConfigFileSource` seam the host passes to `CommandLineParser.Parse`'s third overload (the
  overloads without one use `UnreadableConfigFileSource`, so every `-K` there exits 37).
  `ConfigFileText.Lines` splits the bytes into `ConfigFileLine`s (UTF-8, LF or CR LF, blank and `#`
  lines skipped, undashed names, quoted values and their escapes, text after a value and a missing
  quote refused); the parser reads each line's words as if they stood alone on the command line
  (`CommandLineReading.LineWords`), so an option never takes a value from another line. A refusal
  inside a file is prefixed once by `<file>:<line>: `; at most `MaxConfigFileDepth` (5) files are
  open at once, a cycle and a second `-K -` are refused, a file past 16 MiB and a line past 10 MiB
  too. `--url <listen URL>` adds a listen URL exactly as a bare argument does.
- Control endpoint options (ADR-0124 decision 7, BL-815): `--control <listen URL>` is read by
  `ControlEndpointOptionReader` into `SurlCommandLine.ControlListenUrl` (scheme `http` only,
  refused first; then a malformed listen URL as a bare argument's is; then a host other than
  `localhost`, a four-part IPv4 address in `127.0.0.0/8` or `::1` with no zone), the last one
  winning; `--control-token-file <file>` is kept as a path (`ControlTokenFile`). Each without the
  other is refused once the whole line is read. All four refusals are `(2) ...` with no try-help
  line. Both are in the `security` and `testing` categories; the `control` `--aihelp` topic sits
  beside `exit-codes`. `Surl.Composition` does the rest: `ControlComposition.ReadToken` reads the token
  file at start, and `ComposedServing.ServeAsync` binds the control listener and serves the endpoint on it
  (a `ControlProtocolServer` over a `ComposedControlTarget`).
- Unix domain sockets (ADR-0094 decisions 1 and 2, BL-548): `--unix-socket <path>` and
  `--abstract-unix-socket <name>` (category `surl`) set `SurlCommandLine.UnixSocket`, the last
  one winning. Once the whole line is read `StreamEndpointCombination` (shared with `--named-pipe`) refuses, in order, a
  Unix socket, named pipe and VM socket together (any two), a `-x`/`--proxy` listen URL, a second listen URL, a UDP scheme (`tftp`,
  `coap`, `coaps`, `dns`) and `--http3`, each `option --<name>: <reason>` with exit 2 and the try-help
  line; `Apply` then sets the endpoint on the one listen URL's `ListenUrl.UnixSocket`, `ListenUrl.NamedPipe` or `ListenUrl.VmSocket`. Binding it, and the
  45 refusals, are `Surl.Networking`'s.
- Windows named pipe (ADR-0217 decisions 1 and 3, BL-2838): `--named-pipe <name>` (category `surl`, `OptionArgumentReader.NamedPipeName`,
  read by `NamedPipeAddress.TryCreate`, so its refusal reasons are the address's) sets `SurlCommandLine.NamedPipe`, the last one winning,
  and is read and refused on every platform. Only the binding is Windows-only. `SocketListenerFactory` binds it on Windows and every other
  platform is refused at the bind with exit 45 (BL-2839; `Surl.Composition`'s `FormatBindFailure` words it).
- Hyper-V socket and vsock (ADR-0218 decisions 1 and 2, BL-2846): `--vm-socket <endpoint>` (categories `surl` and `security`, `OptionArgumentReader.VmSocketEndpoint`,
  read by `VmSocketAddress.TryParse`, so its refusal reasons are the address's) sets `SurlCommandLine.VmSocket`, the last one winning, and is read and
  refused on every platform; `StreamEndpointCombination` also refuses it with `--unix-socket`, `--abstract-unix-socket` or `--named-pipe` (naming the
  named pipe before the Unix socket). Binding is `Surl.Networking`'s; `Surl.Composition` words the 45 refusals and writes the `any` loosening warning
  (`VmSocketComposition`, BL-2847).
- TLS-SRP (ADR-0122 decision 6 and Amendments 2, 4 and 6, BL-567), category `tls` (and `auth` for all but
  `--tlsauthtype`): `--tlsauthtype <SRP>` (`OptionArgumentReader.TlsAuthenticationTypeWord`, any case,
  into `TlsAuthenticationType`), `--tlsuser <name>` (`SrpUserName` reading), `--tlspassword <password>`
  (`ArgumentHoldsSecret`), `--srp-verifiers <file>` and `--srp-groups <file>` set the
  `SurlCommandLine` members of those names; `ServesTlsSrp` is true when any is given. Once the whole
  line is read `TlsSrpCombination` refuses, in order, an option without its partner, `--tlsauthtype`
  with no account, no listen URL that uses TLS (it counts the listen URLs given bare or by `--url`
  and the `-x`/`--proxy` listen URLs alike: one counts when it is implicit TLS, as an `https` proxy
  is, or its scheme is `amqp1`, `ftp`, `imap`, `ldap`, `natss`, `pop3`, `smtp` or `xmpp`, or it is a `dns`
  one and `--dns-transport` names `tls` or `https`, never for `quic`, BL-1939), then TLS-SRP beside
  `--http3`, `--cacert`, `--tls-max` below 1.2 or `--tlsv1.3`,
  each `FailedInit` with the try-help line. `--cert` (an RSA key, else exit 58) and `--self-signed` are allowed
  beside TLS-SRP and add the RSA-signed SRP suites (BL-1099). Reading the files is
  `Surl.Composition`'s.
- Log levels (ADR-0033 section 2): `-s`, `-v`, `--log-level`, `--trace` and `--trace-ascii`
  each set `SurlCommandLine.LogLevel`, the last one given winning, and `-S` (`ShowError`)
  turns `none` into `error` once the whole line is read. `TraceFile`, `TraceLayout`,
  `TraceTime` and `LogFile` hold the rest; opening the files is `Surl.Console`'s.
- Help (ADR-0034; these files live in `Surl.Cli.Help.UnitLibrary`, which references this library, ADR-0206 decision 5): `HelpText.Answer` turns a help subject into a `HelpAnswer` - the short
  list, `all`, `category`, one of `HelpCategories.All`, or an option page - laid out to 79
  columns by `HelpLayout`. `ManualText.Text` is the `--manual` text; `VersionText.Compose`
  the `--version` text.
- AI help (ADR-0046; the glossary's "AI help", "AI help topic", "AI help example",
  "argument type" and "exit-code guidance"): `AiHelpText.Answer` (`AiHelpText.cs`) turns an
  `--aihelp` topic into a `HelpAnswer` in Markdown - the overview, one of
  `AiHelpTopics.All` (`AiHelpTopics.cs`, `AiHelpTopic.cs`: every `HelpCategories.All` row
  with its name, description and `HelpCategory.Schemes`, plus `control`, `exit-codes`, `extended` and
  `listen-urls`, found in any case by `AiHelpTopics.TryFind`), `all`, or the unknown-topic
  answer. Its tables are generated, never hand-written: the option table from
  `CommandLineOptions` and each row's `CommandLineOption.ArgumentType`
  (`OptionArgumentType.cs`, paired with its reader in `OptionArgumentReading.cs`), the
  option's left side shared with `HelpText.LeftSide`; the exit-code table from
  `ExitCodeGuidanceTable.All` (`ExitCodeGuidanceTable.cs`, `ExitCodeGuidance.cs`). The
  hand-written paragraphs are `AiHelpProse`'s source constants (`AiHelpProse.cs`); the
  examples are `AiHelpExamples.All` (`AiHelpExamples.cs`, `AiHelpExample.cs`,
  `AiHelpExamplePrecondition.cs`), public so `Surl.Console.UnitTests` can run them.
  `--aihelp [topic]` is a row of `CommandLineOptions` (`CommandLineOptionKind.AiHelp`, no
  short name), read as `--help` reads its subject into `CommandLineParseResult.AiHelpTopic`
  with the outcome `CommandLineOutcome.ShowAiHelp`, which `Surl.Console` answers.
  `AiHelpFactsTests` and `AiHelpTextTests` in `Surl.Cli.Help.UnitTests` fail when an option, a
  topic or a `SurlExitCode` member is missing from it (root `CLAUDE.md`). Work that changes
  what surl does updates the `AiHelpProse` paragraph and the example that describe it in
  the same change, as it does `ManualText`.

Never touch the console here. No code in this library takes a writer: a host hands
`CommandLineParser.Parse` the arguments and, in its longer overloads, the extended schemes
and an `IConfigFileSource`, and renders from `CommandLineParseResult.Request` the text that `HelpText`, `AiHelpText`,
`ManualText` and `VersionText` (`Surl.Cli.Help`) return.
Any change to an option's behaviour updates its `OptionHelp` and the `ManualText` section
that describes it in the same change (ADR-0034 decision 6).

`--mqtt-hold-subscription <count>` (category `mqtt`, ADR-0014 Amendment 1, BL-1721) reads digits only
(`OptionArgumentReader.Number`) into `SurlCommandLine.MqttHoldSubscriptionCount`, `null` when not given, the last one
winning; `Surl.Composition` hands it to the MQTT server. Its `Explanation`, which `--help --mqtt-hold-subscription` and
`--aihelp mqtt` write, the `mqtt` paragraphs in `AiHelpProse` and the manual's MQTT OPTIONS section change together.

`-x`/`--proxy` is read where it is given (`CommandLineParser.ReadProxyListenUrl`) into
`SurlCommandLine.ProxyListenUrls`, not into `ListenUrls`, and is refused beside a Unix socket
(`UnixSocketCombination.RefuseProxy`); the `proxy` help category claims no scheme (ADR-0088 amendment 7).

`--add-header <pattern>=<Name>: <value>` (category `http`, argument `<field>`, ADR-0209, BL-2618):
`ConfiguredResponseHeaderReader` reads each into a `ConfiguredResponseHeader` in `SurlCommandLine.ResponseHeaders`,
refusing in ADR-0209 decision 5's words (`option --add-header: ...`, exit 2, never echoing the pattern or value); the 65th
is refused (`MaxHeaders`, counted across `-K` files). `Surl.Composition` turns the list into `ResponseHeaderDefinition`s
for the HTTP and HTTP/3 servers.

`--sse <path>=<file>` (categories `http` and `testing`, argument `<path>=<file>`, ADR-0220 decision 11, BL-2718): `ConfiguredEventStreamReader`
reads each, split at the first `=`, into a `ConfiguredEventStream` in `SurlCommandLine.EventStreams`, refusing `option --sse: ...`
(exit 2: no `=` or no file, a path not starting with `/` or holding `*`, `?`, `#`, a space or a control character, a path given twice,
the 65th). The file is a local path read at start by `Surl.Composition` (so `CommandLinePathMembers` classifies it); the `-K` line is `sse`.

The WireGuard peer's options (ADR-0219 decision 3, BL-2712), read by `WireGuardOptionReader`; every refusal is exit 2 with a fixed text that holds no key and no key path:
`--wireguard-private-key <file>` (`WireGuardPrivateKeyFile`, `ArgumentHoldsSecret`), `--wireguard-peer <public key>[,<client address>]` (`WireGuardPeers`, `ConfiguredWireGuardPeer`; the key is base64 of 32 bytes and kept in canonical spelling, the address IPv4 or IPv6),
`--wireguard-preshared-key <public key>=<file>` (`WireGuardPresharedKeys`; the 44-character key is cut by length because base64 pads with `=`; `ArgumentHoldsSecret`), `--wireguard-address <address>` (`WireGuardAddress`, default 10.77.0.1; loopback, unspecified, broadcast, multicast and link-local refused),
`--wireguard-mtu <n>` (`WireGuardMtu`, 576 to 1500, default 1420), and the two loosenings with an `Explanation`, `--wireguard-accept-any-peer` (negatable) and `--wireguard-seed <n>` (categories `security` and `testing`). All seven are also in the `wireguard` category (BL-2713), which owns the `wireguard` `--aihelp` topic and claims the `wireguard` scheme (default port 51820, `ExtendedSchemeDefaultPorts`).
`RefuseCombination` (run once the line is read) refuses, in order: any of them without a `wireguard` listen URL, a 65th client, a client twice, a preshared key for a client no option lists or given twice, no client and no `--wireguard-accept-any-peer`, and a tunnel address a client uses. The key files are read at start by `Surl.Composition` (BL-2713: `WireGuardTunnelComposition`), which writes the seed's and `--wireguard-accept-any-peer`'s warnings; `CommandLinePathMembers` classifies the two file options. The `-K` lines are the option names.

`--allow-tcp-forwarding` and `--tcp-forwarding-destination <dest>` (categories `ssh` and `security`, ADR-0051 Amendment 3,
BL-2665): the switch sets `SurlCommandLine.AllowTcpForwarding` (negatable); each destination, kept as written, is added to
`TcpForwardingDestinations`. This library therefore references `Surl.Protocol.Ssh.UnitLibrary`: `TcpForwardingOptionReader.RefuseCombination`,
run once the whole line is read, reads each destination with `SshForwardingRule.TryWithDestination` (the SSH server's own grammar, so the two
cannot differ) and refuses a bad one `(2) --tcp-forwarding-destination: not a destination`, then a destination without the switch
`(2) --tcp-forwarding-destination needs --allow-tcp-forwarding`, both with no try-help line. `Surl.Composition`'s
`TcpForwardingComposition` turns them into the SSH server's `SshTcpForwarding` and writes the warnings.

`--oauth2-client <id:secret>`, `--oauth2-token-path <path>`, `--oauth2-token-lifetime <seconds>` and `--oauth2-allow-http` (categories `auth`,
`http`, `testing` and `security`, ADR-0211 decision 3, BL-2627): `OAuth2OptionReader` reads each client, split at the first `:`, into
`SurlCommandLine.OAuth2Clients` (`OAuth2ClientCredential`, whose `ToString` omits the secret; the row is `ArgumentHoldsSecret`, so no
refusal echoes it); a duplicate id or a 65th is refused as `--add-header`'s 65th is, and the path (default `/oauth2/token`) and
lifetime (default 3600, 1 to 31536000) are checked by their readers. `RefuseCombination` refuses the path, lifetime or
`--oauth2-allow-http` without a client, and a client on a plain `http` listen URL without `--oauth2-allow-http` (exit 2). The
other `--oauth2-*` options are BL-2637's, below. `Surl.Composition` makes the provider.

OpenID Connect options (ADR-0211 decisions 4 and 8, BL-2637), read by `OAuth2OpenIdOptionReader`, each exit 2 on a refusal that holds no id, URI, claim value or key:
`--oauth2-public-client <id>` (`OAuth2PublicClients`, counts toward the 64 clients, an id never also an `--oauth2-client`),
`--oauth2-redirect-uri <id>=<uri>` (`OAuth2RedirectUris`, `OAuth2RedirectUri`; `https` or loopback `http`, no fragment or wildcard, 512 characters, 16 per client, the client must be given),
`--oauth2-user <account>[;<claim>=<value>]...` (`OAuth2Users`, `OAuth2UserDefinition`; claims name, given_name, family_name, preferred_username, email, email_verified, locale; `sub` refused; 64 users),
`--oauth2-signing-key <file>` (`OAuth2SigningKeyFile`, a path, so `CommandLinePathMembers` classifies it),
`--oauth2-issuer <url>` (`OAuth2Issuer`, `http` only with `--oauth2-allow-http`),
`--oauth2-token-format opaque|jwt` (`OAuth2TokenFormat`), `--oauth2-refresh-lifetime <seconds>` (`OAuth2RefreshLifetimeSeconds`, `null` means 86400),
`--oauth2-allow-plain-pkce` (a negatable loosening) and `--oauth2-seed <n>` (`OAuth2Seed`, a loosening in the `testing` category with an `Explanation`).
Every one without a client (`--oauth2-client` or `--oauth2-public-client`) is refused as `NeedsAClient`. `OAuth2OpenIdOptionReader.OpenIdConnectOptions` names the ones that turn the OpenID Connect endpoints on.

`--webdav` (categories `http`, `security` and `testing`, ADR-0213 decision 3, BL-2653): a flag that sets `SurlCommandLine.WebDav`;
not negatable, and given twice is the same as once. It is a loosening (a `PROPFIND` of `Depth: 1` lists folders whatever
`--list-directories` says), so its row has an `Explanation` and is in `AiHelpFactsTests`' testing-and-security list. It is accepted
on any listen URL and takes effect on `http` and `https` ones. `Surl.Composition`'s `WebDavComposition` makes the answerer and
writes the warning when `--list-directories` is absent.

`--set-cookie <name=value[;Attribute...]>` (category `http`, ADR-0189 decision 1, BL-1661): `ConfiguredCookieReader`
reads each by `Surl.Cookies.CookieDefinitionReader` into `SurlCommandLine.Cookies`, refusing in its words (`option
--set-cookie: ...`, exit 2); the 65th is refused (`MaxCookies`, counted across `-K` files like `--fault`).
`Surl.Composition` hands the list to `HttpProtocolServer`, which sets the cookies over HTTP/1.x and HTTP/2, and
to `Http3ProtocolServer`, which sets them over HTTP/3. The `http` paragraph in `AiHelpProse` says so and changes
with it.

`--seed <store>:<operation>[;<argument>=<value>]...` (category `testing` only, not in the short list, ADR-0200 decision 5, BL-2488): `ConfiguredSeedReader` reads each into `SurlCommandLine.Seeds` as a `ConfiguredSeed` (store name, operation name and the argument name/text pairs in the order written, a bare name meaning `true`, a repeated name kept). It checks only the item shape and the store name syntax (the `StoreName` rule); whether the store, the operation and its arguments exist, and that the operation is a seed, are checked at start (BL-2489). A refusal is `option --seed: <reason>`, exit 2.


The Oblivious DoH options (ADR-0222 decision 6, BL-2734), read by `ObliviousDohOptionReader`: `--odoh-target` and `--odoh-proxy` (negatable flags, categories `dns` and `testing`), `--odoh-key <file>` (`OdohKeyFile`, `ArgumentHoldsSecret`, `dns` and `testing`; a path read at start by `Surl.Composition`, so `CommandLinePathMembers` classifies it), and the two loosenings with an `Explanation`, `--odoh-seed <n>` (`OdohSeed`) and `--odoh-proxy-insecure` (`dns`, `security` and `testing`). `RefuseCombination` runs once the line is read and refuses, in order: any of them when the `dns` scheme is not served (`SURL_EXTENSIONS=0`; `UnsupportedProtocol`, `(1) Protocol "dns" not supported`), any without a `dns` listen URL that serves `https` (`--dns-transport https`), `--odoh-key` or `--odoh-seed` without `--odoh-target`, then `--odoh-proxy-insecure` without `--odoh-proxy`; each `(2) <option>: ...` is a fixed text that holds no key and no path. `--odoh-key` and `--odoh-seed` given twice are refused as read (`option --odoh-key: was given twice`). The `-K` lines are the option names. The `dns` `--aihelp` prose and example and the manual's DNS OPTIONS section describe them.
`--dpop-required` (negatable flag, categories `auth` and `http`, ADR-0223 decision 2, BL-2741): sets `SurlCommandLine.DpopRequired`; it only tightens, so it has no `Explanation`. `DpopOptionReader.RefuseCombination` (run once the line is read) refuses it, exit 2 `(2) --dpop-required: needs a token to take: ...`, when the line configures no token: no `--user` with an empty name, no `--user-file` (its content is read at start, so a file is taken as maybe holding one) and no `--oauth2-client` or `--oauth2-public-client`; the text holds no token. BL-2885 added the shaping options, each read by `DpopOptionReader` (every refusal exit 2, a fixed text that holds no thumbprint or seed): `--dpop-bind <jkt>` (repeatable, `DpopBind`, 43 base64url characters, each kept once, the 17th refused `option --dpop-bind: ...`), `--dpop-nonce` (negatable flag, `DpopNonce`), `--dpop-nonce-lifetime <seconds>` (`DpopNonceLifetimeSeconds`, 1 to 86400), `--dpop-iat-window <seconds>` (`DpopIatWindowSeconds`, 1 to 3600), `--dpop-alg <name>` (repeatable, `DpopAlgorithms`, `ES256`, `PS256` or `RS256` only) and `--dpop-seed <n>` (`DpopSeed`, a loosening with an `Explanation`; categories `auth`, `http`, `security`, `testing`); all but the seed are in `auth` and `http`. `RefuseCombination` refuses, in order, `--dpop-bind`, `--dpop-nonce`, `--dpop-iat-window` or `--dpop-alg` without `--dpop-required` (`(2) <option>: needs --dpop-required`), `--dpop-required` with no token, then `--dpop-nonce-lifetime` or `--dpop-seed` without `--dpop-nonce` (`(2) <option>: needs --dpop-nonce`). The `-K` lines are the option names. `Surl.Composition`'s `DpopComposition` makes the requirement.
The MASQUE options (ADR-0216 decision 7, BL-2797), read by `MasqueOptionReader`, categories `masque` and `security`: `--masque-address <address>` (`MasqueAddress`, default 10.78.0.1) and `--masque-client-address <address>` (`MasqueClientAddress`, default 10.78.0.2), each an IPv4 address that is not loopback, unspecified, broadcast, multicast or link-local (as read: `option --masque-address: ...`, exit 2). `RefuseCombination` (once the line is read) refuses, `(2) ...` exit 2, either option without a `masque` listen URL, then the two addresses (each as given or by default) being equal. `--proxy-allow-origin` has no listen-URL refusal, so it is accepted with a `masque` one already (BL-2690). `Surl.Composition` reads both (BL-2883): `MasqueTunnelComposition` builds the `MasqueIpSettings` and the one `MasqueTunnelListeners` of an instance with a `masque` listen URL, and a listen URL whose host is the tunnel address binds inside the tunnel while every other goes through the socket factory. The `-K` lines are the option names.
The Privacy Pass options (ADR-0224 decisions 2, 3 and 7, BL-2750), read by `PrivacyPassOptionReader`, categories `auth` and `http`: `--privacy-pass-issuer` (negatable flag, `PrivacyPassIssuer`), `--privacy-pass-issuer-path <path>` (`PrivacyPassIssuerPath`, default `/privacy-pass/token-request`), `--privacy-pass-issuer-name <name>` (`PrivacyPassIssuerName`, a server name), `--privacy-pass-key <file>` (`PrivacyPassKeyFile`, `ArgumentHoldsSecret`, a path read at start by `Surl.Composition`, so `CommandLinePathMembers` classifies it), `--privacy-pass-token-key <file>` (`PrivacyPassTokenKeyFile`, likewise), `--privacy-pass-seed <n>` (`PrivacyPassSeed`, a loosening with an `Explanation`; categories also `security` and `testing`) and the repeatable `--require-private-token <path>` (`RequirePrivateTokenPaths`). A path is absolute with no `?`, `#`, space, backslash or `..` segment and at most 256 printable characters; one ending in `/` covers everything beneath it. As read (`option --require-private-token: ...`, exit 2): a bad path, a path that overlaps an earlier one, the 65th. `RefuseCombination` (once the line is read) refuses, in order, as `(2) <option>: ...` with a fixed text that holds no key, key path or seed: an issuer path, key or seed without the issuer; a name with neither the issuer nor an origin path; a token key with no origin path (a refusal beyond ADR-0224's list, since it would do nothing); an origin path with neither the issuer nor a token key; a key with a seed; a token key with the issuer; the issuer's request path being the directory's; an origin path covering the directory or the request path. The `-K` lines are the option names. `--privacy-pass-type <1|2>` (`PrivacyPassTypes`, repeatable, read by `PrivacyPassOptionReader.TokenType`; none means type 2 only; given twice is kept once) and `--privacy-pass-voprf-key <file>` (`PrivacyPassVoprfKeyFile`, `ArgumentHoldsSecret`, a path `CommandLinePathMembers` classifies; BL-2812) add to `RefuseCombination`, ahead of the rest and in this order: type 1 with a token key, type 1 without the issuer (only the issuer's secret key checks a type 1 token), a type with neither the issuer nor an origin path, the voprf key without type 1, the voprf key with a seed, and `--privacy-pass-key` when type 2 is not among the types. The `http` `--aihelp` prose and example describe them.

The Oblivious HTTP options (ADR-0215 decisions 3, 4, 7 and 8 and amendment 2, BL-2681), read by `ObliviousHttpOptionReader`, categories `http` and `testing`: `--ohttp-gateway <path>` (`OhttpGatewayPath`, given once), the repeatable `--ohttp-relay <path>=<URL>` (`OhttpRelays`, `ObliviousRelayDefinition`; at most 16; the URL is `http` or `https` with a host, an optional port (the scheme's own by default) and an absolute path, with no user name, password, query or fragment, so `--ohttp-relay /relay=https://host/gateway` is accepted), `--ohttp-key <file>` (`OhttpKeyFile`, `ArgumentHoldsSecret`, given once, a path read at start by `Surl.Composition`, so `CommandLinePathMembers` classifies it), and the two loosenings with an `Explanation` and the `security` category too, `--ohttp-seed <n>` (`OhttpSeed`, given once) and the negatable flag `--ohttp-relay-insecure` (`OhttpRelayInsecure`: an https gateway's certificate is not checked). A path is absolute with no `?`, `#`, space, backslash or `..` segment and at most 256 printable characters. As read (`option --ohttp-relay: ...`, exit 2): a missing `=`, a bad path or URL, a path an earlier relay has, the 17th; a second `--ohttp-gateway`, `--ohttp-key` or `--ohttp-seed` is `was given twice`. `RefuseCombination` (once the line is read) refuses, in order, as `(2) <option>: ...` with a fixed text that holds no key, key path or seed: a relay at the gateway's path or its well-known path (it would forward to itself), a key or seed without `--ohttp-gateway`, and `--ohttp-relay-insecure` with no https relay. The `-K` lines are the option names. The `http` `--aihelp` prose and example are BL-2683's.

`--compression-dictionary <path>[;match=<pattern>][;match-dest=<dest>[,<dest>...]][;id=<text>]` (categories `compression`, `http` and `testing`, argument `dictionary`, ADR-0214 decision 2, BL-2671): `ConfiguredCompressionDictionaryReader` reads each into a `ConfiguredCompressionDictionary` in `SurlCommandLine.CompressionDictionaries` and checks only its shape, refusing `option --compression-dictionary: ...` (exit 2, never echoing a path or value): no path, a `;` part that is not `key=value`, a key other than `match`, `match-dest` and `id`, a key twice, a path given twice, the 17th. `%3B`, `%3D` and `%25` in a value are decoded. Whether the path, pattern, destinations and id are acceptable is the HTTP server's `CompressionDictionaryRule.TryCreate`, run by `Surl.Composition` at start, because this library does not reference `Surl.Protocol.Http`. The `-K` line is `compression-dictionary`. It adds the `compression` help category (no schemes), so `--aihelp compression` is a topic with its own About paragraphs and examples; the `http` prose is BL-2673's.
`--otlp-receiver` (negatable flag) and `--otlp-path-prefix <path>` (categories `http` and `testing`, ADR-0212 decision 2, BL-2646), read by `OtlpReceiverOptionReader`: they set `SurlCommandLine.OtlpReceiver` and `OtlpPathPrefix` (`null` when not given). Neither loosens anything, so neither has an `Explanation`. A prefix starts with `/`, is printable ASCII of at most 128 bytes with no `?`, `#`, `%` or `..` segment (as read: `option --otlp-path-prefix: <reason>`, exit 2) and has one trailing `/` dropped (so `/` alone is the empty prefix). `RefuseCombination` (once the line is read, with the listen URLs) refuses, exit 2 with the try-help line, `option --otlp-receiver: needs an HTTP listen URL` when no `http` or `https` listen URL is given, and `option --otlp-path-prefix: needs --otlp-receiver`. The `-K` lines are the option names. `Surl.Composition`'s `OtlpComposition` builds the receiver; the `http` `--aihelp` prose and example are BL-2648's.
`--resumable-uploads` (negatable flag) and `--resumable-upload-lifetime <seconds>` (categories `http` and `testing`, ADR-0221 decision 2, BL-2726), read by `ResumableUploadsOptionReader`: they set `SurlCommandLine.ResumableUploads` and `ResumableUploadLifetimeSeconds` (`null` when not given, meaning 3600; 1 to 604800, digits only, as read: `option resumable-upload-lifetime: the lifetime must be 1 to 604800 seconds`, exit 2). Neither has an `Explanation` (`--allow-uploads` is the loosening and is required). `RefuseCombination` (once the line is read) refuses, exit 2 with the try-help line, `option resumable-uploads: needs --allow-uploads` and then `option resumable-upload-lifetime: needs --resumable-uploads`. The `-K` lines are the option names. `Surl.Composition`'s `ResumableUploadsComposition` builds the book; the `http` `--aihelp` prose and example are BL-2728's, `Surl.Api` is BL-2727's.

`--ws-subprotocol <name>` (repeatable) and `--ws-subprotocol-required` (negatable flag), category `websocket` (ADR-0225 decision 3, BL-2768), read by `WebSocketSubprotocolOptionReader`: they set `SurlCommandLine.WsSubprotocols` (each accepted name once, in the order given) and `WsSubprotocolRequired`. The names are `graphql-transport-ws`, `wamp.2.json` and `v12.stomp`, matched exactly; any other is refused as read, exit 2, `option --ws-subprotocol: the name must be graphql-transport-ws, wamp.2.json or v12.stomp` (the given name is never echoed). Neither loosens anything, so neither has an `Explanation`. `RefuseCombination` (once the line is read, with the listen URLs) refuses, exit 2 with the try-help line, `option ws-subprotocol-required: needs --ws-subprotocol` and `option ws-subprotocol: needs a ws or wss listen URL`. Both are accepted beside `--ws-echo` (the chosen subprotocol wins, echo is the fallback). The `-K` lines are the option names. `Surl.Composition`'s `WebSocketSubprotocolComposition` builds the set; the `websocket` `--aihelp` prose and example are BL-2770's, `Surl.Api` is BL-2769's.

`--accept-ch <pattern>=<hint>[,<hint>...]`, `--critical-ch <pattern>=<hint>[,<hint>...]` and `--vary <pattern>=<Field>:<value>=<file>` (category `http`, arguments `<hints>` and `<variant>`, ADR-0226 decisions 1, 3, 4 and 6, BL-2774), read by `ClientHintOptionReader`: each `--accept-ch` and `--critical-ch` is a `ConfiguredClientHintHeader` in `SurlCommandLine.AcceptClientHints` and `CriticalClientHints` (one to 32 hints of letters, digits and `-`, a repeat without case dropped), each `--vary` a `ConfiguredClientHintVariant` in `ClientHintVariants` (the field never `Authorization` or `Cookie`, the value at most 256 bytes and split from the file at the last `=`, the file a content-store path with a leading `/` added and no empty, `.`/`..`, backslash, CR, LF or NUL part). A refusal is `option --<name>: <fixed text>`, exit 2, never echoing a pattern or value (a refused `--critical-ch` hint is named); each option is counted to 64 across the line and every `-K` file (`no more than 64 items`, `no more than 64 rules`), and `RefuseCombination` (once the line is read) refuses a `--critical-ch` hint no `--accept-ch` item with the identical pattern names. The `-K` lines are the option names. `Surl.Composition` turns the lists into the HTTP and HTTP/3 servers' rules; the `--aihelp` prose and example are BL-2776's and `Surl.Api` is BL-2775's.
`--ws-extended-connect <version>` (repeatable), categories `websocket` and `http` (ADR-0227 decision 3, BL-2881), read by `WebSocketExtendedConnectOptionReader`: it sets `SurlCommandLine.WsExtendedConnect` (each accepted value once, in the order given). The values are `h2` and `h3`, matched exactly; any other is refused as read, exit 2, `option --ws-extended-connect: the version must be h2 or h3` (the given value is never echoed). It loosens nothing, so it has no `Explanation`. `RefuseCombination` (once the line is read, with the listen URLs) refuses, exit 2 with the try-help line and in this order, `option ws-extended-connect: needs a ws or wss listen URL`, then for `h3` `option ws-extended-connect: h3 needs an https listen URL` and `option ws-extended-connect: h3 needs --http3`. The `-K` line is the option name. `Surl.Composition` serves `h2` by giving the `ws` server `servesHttp2` (BL-2881); the `wss` ALPN offer and the HTTP/3 handler registration are BL-2782's, the `websocket` and `http` `--aihelp` prose BL-2783's.

`--syslog-transport` (ADR-0232 decision 2, BL-3025) is read as `--dns-transport` is, into `SurlCommandLine.SyslogTransports`; `ExtendedSchemeDefaultPorts` knows `syslog` 514 and `syslogs` 6514, and `ConfiguredFaultReader` refuses `error` and `refuse-login` for both. `Surl.Composition` registers the servers (BL-3026); the `syslog` help category, `--aihelp` topic and example are in `HelpCategories` and `Surl.Cli.Help`.
