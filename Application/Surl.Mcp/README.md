# Surl.Mcp

`surl-mcp`: an MCP server on standard input and output whose tools let an AI agent start, list
and stop Surl protocol servers and see what their clients sent. Surl is the server-side mate of
curl: for each protocol upstream curl speaks, it is the server that answers.

## Run it

The `Surly.Surl.Mcp` NuGet package is a .NET tool package of type `McpServer`, on nuget.org from
0.1.12. An MCP client runs it with

```
dnx Surly.Surl.Mcp
```

or after `dotnet tool install --global Surly.Surl.Mcp`, as `surl-mcp`.
[GitHub releases](https://github.com/StewartScottRogers/Surl/releases) from `v0.1.10` carry it as a
`.nupkg` file too. To use the file of 0.1.10 or 0.1.11, download it into a folder, give either command
`--add-source <folder>` and name the version (`dnx Surly.Surl.Mcp@0.1.11`, or `--version 0.1.11` on
`dotnet tool install`). A release's `surl-mcp-<rid>` archives hold the same server as a native binary
that needs no .NET runtime.

## Tested with Claude Code

| What was tested | Claude Code releases | How |
| --- | --- | --- |
| The source after 1.0.1, front door included (not yet in a release), on Windows, 2027-01-02 | 2.1.358 | `Test-SurlMcpInClaudeCode.ps1`, here and on GitHub |
| The same | 2.1.357, 2.1.356 | The same test on GitHub's Windows runner only (run 53278890634) |

The test starts a real Claude Code with `surl-mcp` as its MCP server, healthy and with a missing feature, a garbage
reply, a hang and a crash injected behind the front door, and checks that Claude Code starts and its tool calls carry
on. It tests the .NET tool build, not the native binaries. The `MCP compatibility` workflow runs it on the newest Claude
Code release and the two before it for a change to `surl-mcp`, and daily on the newest. The published 1.0.0 and 1.0.1
have not been tested this way and have no front door.

Claude Code gives an MCP server 30 seconds to connect, as long as the front door gives the server behind it. When that
server hangs, Claude Code carries on but shows `surl-mcp` as failed, and the front door's explanation reaches it only
when `MCP_TIMEOUT` is longer (tried with 60000).

## Going back to the previous release

From 1.0.1 to 1.0.0:

```
dotnet tool update --global Surly.Surl.Mcp --version 1.0.0 --allow-downgrade
```

From a later release, name the version before it. This command was tried with `--tool-path <folder>` in place of
`--global`. Neither 1.0.0 nor 1.0.1 has the front door described below. `surl-mcp` saves no settings, so there is
nothing to convert.

## Tools

- `start_server` - starts a server from listen URLs and `surl`'s own options, with in-memory files, cookies and
  [start-time seeds](#start-time-seeds) of its Redis keyspace, LDAP directory and DNS zones.
- `list_servers` - lists the servers this host started.
- `stop_server` - stops one.
- `get_exchanges` - the bytes each client sent and was answered, with the listen URL and scheme of each
  exchange, filtered by scheme and listen URL.
- `get_events` - the events a server kept (exchanges started and ended, logins judged, store changes, faults
  applied, hooks failed, and the kinds `consumer_group_changed`, `cookie_received`, `tunnel_session`, `masque_tunnel`, whose `tunnel_kind` is `connect-udp` or `connect-ip`, `oblivious_dns`, `oblivious_request` and `peer_refused`), filtered by kind,
  scheme, listen URL, account, `store`, `name`, `change` and sequence. An exchange's bytes are never kept as events;
  `get_exchanges` gives them.
- `wait_for_event` - waits up to `timeout_ms` (1 to 60000 milliseconds) for the first event matching the
  same filters, or answers `timed_out`. `store` is a store in snake_case (`content`, `mail`, `bus`, ...) and
  `name` a path, mailbox, topic, queue, key or account, matched exactly or as a segment prefix
  (`/uploads` matches `/uploads/a.txt`, not `/uploads2`), case-sensitive; `change` is the name of the store
  change (`seeded`, `reset`, `written`, `deleted`, or an additional store's own, such as `event_added`), a
  lower-case name of letters, digits and single underscores; only store changes match any of the three.
- `seed_mail`, `put_file`, `delete_file`, `set_file_read_only`, `set_file_owner`, `create_link`, `publish_message`, `add_account`, `remove_account`, `add_proxy_account`, `remove_proxy_account`, `add_tls_srp_account`, `remove_tls_srp_account`, `set_account_password`, `set_proxy_account_password`, `set_tls_srp_account_password` - change a
  running server's stores as a test would. `delete_file` takes a request `path` and answers `{path}`;
  `no file at <path>` when nothing, a folder or a hidden path is there. `set_file_read_only` takes `path` and `read_only` and answers `{path, read_only}`, with the same errors. `set_file_owner` takes `path`, `owner` and `group` (0 to 4294967295) and answers `{path, owner, group}`; a folder has an owner too, and `no file at <path>` means nothing is there. `create_link` takes `path` and `target` and answers `{path, target}`, the target as kept (absolute); it needs `--allow-peer-links` in `arguments`. `read_link` takes `path` and answers `{path, target}`, or `no link at <path>`. `remove_account` takes a `user`
  (an account given at start too; an empty string names the Bearer-token account) and answers `{user}`;
  `server <id> has no account <user>` when it holds no such account, or
  `server <id> has no Bearer-token account` for an empty `user`. Removing the last account adds a `warning`
  member and a second text block, both
  `server <id> has no local account left; it still asks for a login wherever it did`. Neither
  tool needs a client permission (ADR-0161; tests in `DeleteAndRemoveToolsTests`).
  `seed_mail` resolves its `to` as SMTP's `RCPT TO` does (ADR-0050 decision 5, ADR-0102 decision 1.1): without
  a mail domain only the local part counts, matched exactly or else ignoring case, and the domain is ignored,
  so `ALICE@example.com` and `alice@other.org` both deliver to account `alice`. With `--mail-domain`, its
  routing applies and a recipient outside every domain is refused.
- `set_key`, `add_ldap_entries`, `add_dns_zone` - seed the Redis keyspace, the LDAP directory and the DNS
  zones (ADR-0158). `set_key` takes a `key` and a `value` (UTF-8 text, or `key_base64` and `value_base64`;
  together at most 16 MiB), an optional `database` (0 to 15) and `expire_ms` (1 to 31536000000), and answers
  `{key, database, event_name, byte_count}` without echoing the value. `key_base64` takes the place of `key`
  for a key that is not UTF-8, or that holds a control character other than tab, CR and LF; `event_name` is the
  name of the store change (`<database>/<key>`) and `byte_count` the length of the value. `add_ldap_entries`
  takes `ldif` and answers `{entry_count}`; `add_dns_zone` takes `apex` and `zone_text` and answers
  `{apex, byte_count}`. A `changetype:` record, a second zone for an apex, a key past the keyspace's bounds, or
  a seed of a store no listen URL of the server serves (`redis` or `rediss` for the keyspace, `ldap` or `ldaps`
  for the directory, `dns` for the zones) is refused with the store's own words.
- `reset_server`, `snapshot_server`, `restore_server` - return a server's stores, the three above included, and
  the AMQP 0-9-1 and MQTT 5 broker state, to their configured state, or save and restore them. `reset_server`
  returns the Redis keyspace, the LDAP directory and the DNS zones to `start_server`'s
  [start-time seeds](#start-time-seeds): what `set_key`, `add_ldap_entries` and `add_dns_zone` added since is
  dropped, a start-time key changed or removed since is back, and each expiry is measured again from the reset.
  A server with a store on disk (`--directory`) refuses a reset.
- `list_mailboxes`, `list_messages`, `read_message`, `read_file`, `list_files`, `browse_queue`,
  `read_retained_message`, `read_log` - read back what a client left (ADR-0164), each with a `server_id`.
  They are `list_mailboxes` (`owner`), `list_messages` (`owner`, `mailbox`, `after_uid`, `limit`),
  `read_message` (`owner`, `mailbox`, `uid`), `read_file` (`path`), `list_files` (`path`, `after_name`,
  `limit`), `browse_queue` (`queue`, `after_position`, `limit`), `read_retained_message` (`topic`) and
  `read_log` (`topic`, `from_offset`, `limit`). `read_key` (`key` or `key_base64`, `database`) and `list_keys`
  (`pattern`, `after_key`, `limit`, `database`) read back the Redis keyspace, `read_directory` (`{"ldif"}`, `userPassword` values omitted) the LDAP directory, and `read_zone` (`{"apex","zone"}` for one `apex`, else `{"zones":[...]}`) the DNS zones, the same way (ADR-0164 decision 9): a key
  with its type, size, expiry and, for a string, its value; a listing never holds a value. Bytes come back as
  `text` only when they are well-formed UTF-8 with no control character other than tab, CR and LF, and as
  `base64` otherwise (a log key as `key` or `key_base64`). One item is at most 16 MiB and a list takes `limit` 1 to
  1000 (default 100) with `has_more`. A read changes nothing, publishes no event and trips no fault. An absent
  owner, mailbox, UID, file, queue or log, or a breach of a bound, is `isError: true` with the reason; an
  absent retained message answers `{"retained": false}`, not an error.
- `list_store_operations`, `run_store_operation` - work with any store through the operations it describes
  (ADR-0200 decision 5), so a store added later needs no new tool. `list_store_operations` takes a `server_id`
  and answers `{stores: [{store, operations: [{name, kind, description, arguments}]}]}`, each `kind` being
  `seed`, `read` or `list`. `run_store_operation` takes `server_id`, `store`, `operation` and an optional
  `arguments` object (text as a string, an integer as a whole number, a flag as a boolean, bytes as base64) and
  answers `{store, operation, kind, result}`. An unknown store or operation, a bad argument or the store's own
  refusal is `isError: true` with the reason. The seed operations never trip a fault rule.
- `add_fault`, `list_faults`, `remove_fault` - make a listener, account or path misbehave on purpose. There
  is no clear-faults tool (ADR-0161).

The `surl://aihelp` resources carry `surl --aihelp`'s topics.

## Turning it off, and the time limit

While the file `%LOCALAPPDATA%\darkfactory\tools-off` (without `LOCALAPPDATA`,
`~/.local/share/darkfactory/tools-off`) exists, no tool runs: each call is answered `isError: true`, naming the
file; delete it to turn the tools back on. Servers already running stay up until the session ends. Every tool call
is answered within 120 seconds: a tool that has not finished by then is told to stop and the call is answered
`isError: true`
([ADR-0257](https://github.com/StewartScottRogers/Surl/blob/master/Documentation/Planning/Decisions/ADR-0257-surl-mcp-honours-the-tools-off-switch-and-limits-every-tool-call.md)).

## When it cannot run

An MCP client talks to a small front door, which runs the server itself as a child `surl-mcp` process. When the
server cannot start, does not answer the handshake within 30 seconds or ends badly, the front door answers the
client: `surl-mcp` is off line, why, and how to update it or turn it off. After three failures in a row it is not
started again until `surl-mcp`, the client or its options change, or you delete the count file the message names
([ADR-0258](https://github.com/StewartScottRogers/Surl/blob/master/Documentation/Planning/Decisions/ADR-0258-surl-mcp-talks-to-its-client-through-a-front-door-that-runs-the-real-tool-as-a-child.md)).
A client asking for a protocol revision newer than `surl-mcp` knows is answered `2025-06-18` with a note.

## Start-time seeds

Four optional `start_server` properties give a server's stores what they hold from the start (ADR-0158
decisions 3, 4 and 9; ADR-0234 decision 11):

| Property | Shape |
| --- | --- |
| `redis_keys` | An array of Redis string keys, each as `set_key` takes it: exactly one of `key` and `key_base64`, exactly one of `value` and `value_base64`, and optionally `database` (0 to 15, default 0) and `expire_ms` (1 to 31536000000, default never) |
| `memcached_items` | An array of memcached items: exactly one of `key` and `key_base64`, exactly one of `value` and `value_base64`, and optionally `flags` (0 to 4294967295, default 0) and `expire_ms` (1 to 31536000000, default never). A key is 1 to 250 bytes with no space, carriage return or line feed, a value at most 1048576 bytes. While the server runs, `run_store_operation` seeds, reads and lists them (store `memcached`: `set_item`, `read_item`, `list_items`) |
| `directory_ldif` | A non-empty string of LDIF content records, as `add_ldap_entries`' `ldif` |
| `dns_zones` | An array of `{"apex", "zone_text"}`, both required and non-empty, as `add_dns_zone` takes them |

```json
{
  "listen_urls": ["redis://127.0.0.1:0", "ldap://127.0.0.1:0", "dns://127.0.0.1:0"],
  "arguments": ["--allow-anonymous"],
  "redis_keys": [
    {"key": "greeting", "value": "hello"},
    {"key_base64": "cmF3", "value_base64": "Ynl0ZXM=", "database": 2, "expire_ms": 60000}
  ],
  "directory_ldif": "dn: dc=example,dc=com\nobjectClass: domain\ndc: example\n",
  "dns_zones": [{"apex": "example.com", "zone_text": "$TTL 3600\n@ IN SOA ns.example.com. host.example.com. 1 7200 3600 1209600 300\nwww IN A 192.0.2.1\n"}]
}
```

They are applied before any listener binds (keys, then items, then entries, then zones), publish `seeded` store changes
`get_events` finds, and are what `reset_server` returns to. No local path is read. The whole `tools/call`
message is at most 4 MiB. A refused call starts nothing:

| What is wrong | Answer |
| --- | --- |
| The input schema refuses it: an unknown property of an item, a wrong type, a `database` or `expire_ms` out of range, a zone without `apex` or `zone_text`, an empty `apex`, `zone_text` or `directory_ldif` | JSON-RPC error `-32602` naming the path, such as `arguments.redis_keys[1].ttl: not allowed` |
| A `redis_keys` item's content: both or neither of `key` and `key_base64`, or of `value` and `value_base64`, an empty key, bad base64 | `isError: true` naming the item, such as `redis_keys[1]: give exactly one of key and key_base64` |
| A store refuses the seed, or no listen URL serves the store | `isError: true` with the refusal, such as `Keyspace: A key in database 0 was refused: This instance holds no Redis keyspace.` |

A `memcached_items` item is refused the same two ways. No answer shows a Redis or memcached value. A store's refusal of `directory_ldif` or of a zone is in the store's own words,
which may quote part of the text.

## Options

| Option | Does |
| --- | --- |
| `--root <dir>` | Confines local paths to `<dir>` (else `SURL_MCP_ROOT`); with neither, no option may name a local path |
| `--allow-non-loopback` | Lets a listen URL name a host other than loopback |
| `--max-servers <n>` | Runs at most `<n>` servers at once, 1 to 64 (default 8) |
| `--log-level <level>` | Logs each server at `none`, `error`, `info`, `verbose` or `trace` (default `info`) |
| `--help`, `--version` | Show the help or the version and exit |

Secure by default: every listen URL must be loopback unless the host was started with
`--allow-non-loopback`, and each server is as strict as `surl` with the same options. Standard
output carries only MCP messages; every log line goes to standard error.
