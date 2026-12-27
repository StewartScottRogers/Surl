namespace Surl.Extended.Protocol.Memcached;

/// <summary>What composition tells <see cref="MemcachedServer"/> about who may use it (ADR-0234 decision 5).</summary>
public sealed record MemcachedServerOptions
{
    /// <summary>Whether <c>--allow-anonymous</c> was given, so no connection needs a login.</summary>
    public bool AllowsAnonymous { get; init; }

    /// <summary>
    /// Whether <c>--allow-plaintext-auth</c> was given. The server applies it to the login under the
    /// key <c>auth</c> made where no login is needed; a login before that is judged by the policy.
    /// </summary>
    public bool AllowsPlaintextAuth { get; init; }
}
