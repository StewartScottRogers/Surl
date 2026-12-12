namespace Surl.OpenIdProvider;

/// <summary>
/// What a change to the client book or the token book did (ADR-0211, decision 6, part 2).
/// </summary>
public enum OAuth2BookChangeKind
{
    /// <summary>A client was added or a token was issued.</summary>
    Written,

    /// <summary>A client was removed or a token was revoked.</summary>
    Deleted,
}
