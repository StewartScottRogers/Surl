namespace Surl.Cli.Help;

internal static partial class AiHelpProse
{
    /// <summary>The <c>redis</c> topic's <c>About</c> paragraphs.</summary>
    private static IReadOnlyList<string> RedisAbout =>
    [
        "The Redis server answers Redis clients for `redis` and `rediss` listen URLs. It is an extended server (see the extended topic): it is judged by the RESP specification (https://redis.io/docs/latest/develop/reference/protocol-spec/), not by upstream curl, which has no `redis` scheme. One server answers both schemes, so one keyspace spans every Redis listen URL of the run; the keyspace is kept in memory only and is lost when surl stops.",
        "Login (`AUTH`) is judged by the accounts allowed on `redis` (`--user`, `--user-file`); without an account a login is refused unless `--allow-anonymous` is given.",
        "Over `redis://` without `--allow-plaintext-auth` every `AUTH` is answered `-WRONGPASS invalid username-password pair or user is disabled.`, a right password included, because the policy refuses a clear-text login before it checks the password; `rediss://` or `--allow-plaintext-auth` logs in.",
        "`redis` is plain text. `rediss` is the same server inside TLS from the first byte, so a `rediss` listen URL needs `--cert`, `--self-signed` or TLS-SRP (see the tls topic). The default port of both is 6379.",
    ];
}
