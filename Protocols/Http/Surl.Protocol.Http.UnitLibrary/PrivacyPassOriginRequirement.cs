using Surl.PrivacyPass;

namespace Surl.Protocol.Http;

/// <summary>
/// What a Privacy Pass origin holds (ADR-0224 decision 4): the token key it trusts and advertises, the paths that need a token, the issuer
/// name it challenges with when it is not the request's own authority, and this instance's spent set. A chosen path is answered
/// <c>401</c> with a <c>PrivateToken</c> challenge until a request carries a token for it that verifies and is unspent.
/// </summary>
public sealed class PrivacyPassOriginRequirement
{
    /// <summary>The most chosen paths.</summary>
    public const int MaximumPaths = 64;

    private readonly string[] _paths;

    private readonly PrivacyPassTokenChecker _checker;

    /// <summary>Makes the requirement.</summary>
    /// <param name="tokenKey">The one token key trusted, and advertised in every challenge's <c>token-key</c>.</param>
    /// <param name="paths">The chosen paths: absolute, no query, fragment or <c>..</c> segment; one ending in <c>/</c> covers everything beneath it, any other is exact. One to <see cref="MaximumPaths"/>.</param>
    /// <param name="issuerName">The <c>issuer_name</c> of every challenge, or <see langword="null"/> for the authority of the request's <c>Host</c> (the issuer is this instance).</param>
    /// <param name="spentTokens">The spent set, or <see langword="null"/> for a new one.</param>
    /// <exception cref="ArgumentNullException">The key or the paths are null.</exception>
    /// <exception cref="ArgumentException">There is no path, too many, or one is not a plain absolute path.</exception>
    public PrivacyPassOriginRequirement(TokenKey tokenKey, IEnumerable<string> paths, string? issuerName = null, PrivacyPassSpentTokens? spentTokens = null)
    {
        ArgumentNullException.ThrowIfNull(tokenKey);
        ArgumentNullException.ThrowIfNull(paths);
        _paths = [.. paths];
        if (_paths.Length is 0 or > MaximumPaths || _paths.Any(path => path is null || !IsPlainAbsolutePath(path)))
        {
            throw new ArgumentException($"A Privacy Pass origin needs 1 to {MaximumPaths} absolute paths with no query, fragment or '..' segment.", nameof(paths));
        }

        TokenKey = tokenKey;
        IssuerName = issuerName;
        SpentTokens = spentTokens ?? new PrivacyPassSpentTokens();
        _checker = new PrivacyPassTokenChecker([tokenKey]);
    }

    /// <summary>The name of the store the spent set is held in, <c>privacy_pass</c> (a store name has no hyphen), which changes of the set are published under.</summary>
    public static Surl.Protocol.Abstractions.StoreName StoreName { get; } = new("privacy_pass");

    /// <summary>The trusted token key.</summary>
    public TokenKey TokenKey { get; }

    /// <summary>The configured <c>issuer_name</c>, or <see langword="null"/> for the request's own authority.</summary>
    public string? IssuerName { get; }

    /// <summary>The spent set.</summary>
    public PrivacyPassSpentTokens SpentTokens { get; }

    internal PrivacyPassTokenChecker Checker => _checker;

    /// <summary>Whether a request path needs a token.</summary>
    /// <param name="path">The request path without its query.</param>
    /// <returns>True when a chosen path is it, or a chosen folder (one ending in <c>/</c>) holds it.</returns>
    public bool Claims(string path)
    {
        ArgumentNullException.ThrowIfNull(path);

        return _paths.Any(chosen => chosen.EndsWith('/') ? path.StartsWith(chosen, StringComparison.Ordinal) : path == chosen);
    }

    private static bool IsPlainAbsolutePath(string path) =>
        path.StartsWith('/')
        && path.IndexOfAny(['?', '#', ' ', '\\']) < 0
        && !path.Split('/').Contains("..", StringComparer.Ordinal);
}
