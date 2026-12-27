namespace Surl.Cli.Help;

internal static partial class AiHelpProse
{
    /// <summary>The <c>memcached</c> topic's <c>About</c> paragraphs.</summary>
    private static IReadOnlyList<string> MemcachedAbout =>
    [
        "The memcached server answers memcached text-protocol clients for `memcached` and `memcacheds` listen URLs. It is an extended server (see the extended topic): it is judged by memcached's protocol description (https://github.com/memcached/memcached/blob/1.6.39/doc/protocol.txt), not by upstream curl, which has no `memcached` scheme. One server answers both schemes, so one cache spans every memcached listen URL of the run, apart from the Redis keys; the cache is kept in memory only, with or without `--directory`, and is lost when surl stops.",
        "It answers `get`, `gets`, `gat`, `gats`, `set`, `add`, `replace`, `append`, `prepend`, `cas`, `delete`, `incr`, `decr`, `touch`, `flush_all`, `version`, `verbosity`, `stats` and `quit`; `version` is `VERSION 1.6.39`, any other line is `ERROR`, and a line that ends like an HTTP request line closes the connection. The meta commands, the binary protocol and UDP are not served. Writing needs no `--allow-uploads`: nothing reaches the served directory.",
        "A connection logs in with a `set` whose data is `<user> <password>`, such as `set auth 0 0 12`, then `alice s3cret`; the answer is `STORED` and nothing is stored. The login is judged by the accounts allowed on `memcached` (`--user`, `--user-file`), and until it is made every other line is `CLIENT_ERROR unauthenticated`. `--allow-anonymous` needs no login.",
        "Over `memcached://` without `--allow-plaintext-auth` every login is answered `CLIENT_ERROR authentication failure`, a right password included; `memcacheds://` or `--allow-plaintext-auth` logs in.",
        "`memcached` is plain text. `memcacheds` is the same server inside TLS from the first byte, so a `memcacheds` listen URL needs `--cert`, `--self-signed` or TLS-SRP (see the tls topic). The default port of both is 11211, so serving both takes two ports.",
        "A value holds at most 1048576 bytes, or `--max-filesize` when that is smaller, and the cache at most 67108864 key and value bytes and 1000000 items; nothing is removed to make room. A command line may be `--max-line` bytes long, a `get`, `gets`, `gat` or `gats` line of a connection that needs no login or has logged in 1048576, and a longer line closes the connection with no reply.",
        "`--fault` `error` answers `SERVER_ERROR <reply>` in place of a command, and `out-of-space` answers a storing command `SERVER_ERROR out of memory storing object` and stores nothing. The items are reset, snapshotted and restored with the other stores, under the store name `memcached`.",
    ];
}
