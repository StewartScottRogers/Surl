using System.Buffers.Binary;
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

    private readonly PrivacyPassTokenChecker? _checker;

    private readonly VoprfTokenChecker? _voprfChecker;

    /// <summary>Makes the requirement.</summary>
    /// <param name="tokenKey">The one token key trusted, and advertised in every challenge's <c>token-key</c>.</param>
    /// <param name="paths">The chosen paths: absolute, no query, fragment or <c>..</c> segment; one ending in <c>/</c> covers everything beneath it, any other is exact. One to <see cref="MaximumPaths"/>.</param>
    /// <param name="issuerName">The <c>issuer_name</c> of every challenge, or <see langword="null"/> for the authority of the request's <c>Host</c> (the issuer is this instance).</param>
    /// <param name="spentTokens">The spent set, or <see langword="null"/> for a new one.</param>
    /// <exception cref="ArgumentNullException">The key or the paths are null.</exception>
    /// <exception cref="ArgumentException">There is no path, too many, or one is not a plain absolute path.</exception>
    public PrivacyPassOriginRequirement(TokenKey tokenKey, IEnumerable<string> paths, string? issuerName = null, PrivacyPassSpentTokens? spentTokens = null)
        : this(tokenKey ?? throw new ArgumentNullException(nameof(tokenKey)), null, paths, issuerName, spentTokens)
    {
    }

    /// <summary>Makes a requirement that trusts a type 2 key, a type 1 key or both (ADR-0224 decision 1, BL-2812).</summary>
    /// <param name="tokenKey">The type 2 token key trusted and advertised, or <see langword="null"/>.</param>
    /// <param name="voprfKey">The type 1 issuer key trusted, or <see langword="null"/>; its secret half checks a type 1 token, so only an instance that is also the type 1 issuer holds one.</param>
    /// <param name="paths">The chosen paths, as the other constructor takes them.</param>
    /// <param name="issuerName">The <c>issuer_name</c> of every challenge, or <see langword="null"/>.</param>
    /// <param name="spentTokens">The spent set, or <see langword="null"/> for a new one.</param>
    /// <exception cref="ArgumentNullException">The paths are null.</exception>
    /// <exception cref="ArgumentException">Neither key is given, or the paths are unusable.</exception>
    public PrivacyPassOriginRequirement(TokenKey? tokenKey, VoprfIssuerKey? voprfKey, IEnumerable<string> paths, string? issuerName = null, PrivacyPassSpentTokens? spentTokens = null)
    {
        if (tokenKey is null && voprfKey is null)
        {
            throw new ArgumentException("A Privacy Pass origin trusts at least one token key.", nameof(tokenKey));
        }

        ArgumentNullException.ThrowIfNull(paths);
        _paths = [.. paths];
        if (_paths.Length is 0 or > MaximumPaths || _paths.Any(path => path is null || !IsPlainAbsolutePath(path)))
        {
            throw new ArgumentException($"A Privacy Pass origin needs 1 to {MaximumPaths} absolute paths with no query, fragment or '..' segment.", nameof(paths));
        }

        TokenKey = tokenKey;
        IssuerName = issuerName;
        SpentTokens = spentTokens ?? new PrivacyPassSpentTokens();
        VoprfKey = voprfKey?.PublicKey;
        _checker = tokenKey is null ? null : new PrivacyPassTokenChecker([tokenKey]);
        _voprfChecker = voprfKey is null ? null : new VoprfTokenChecker(voprfKey);
    }

    /// <summary>The name of the store the spent set is held in, <c>privacy_pass</c> (a store name has no hyphen), which changes of the set are published under.</summary>
    public static Surl.Protocol.Abstractions.StoreName StoreName { get; } = new("privacy_pass");

    /// <summary>The trusted type 2 token key, or <see langword="null"/> when the origin trusts type 1 only.</summary>
    public TokenKey? TokenKey { get; }

    /// <summary>The public half of the trusted type 1 key, or <see langword="null"/> when the origin trusts type 2 only.</summary>
    public VoprfTokenKey? VoprfKey { get; }

    /// <summary>The configured <c>issuer_name</c>, or <see langword="null"/> for the request's own authority.</summary>
    public string? IssuerName { get; }

    /// <summary>The spent set.</summary>
    public PrivacyPassSpentTokens SpentTokens { get; }

    /// <summary>The token types the origin challenges for, type 2 then type 1.</summary>
    internal IReadOnlyList<ushort> ServedTypes =>
        [.. _checker is null ? (ushort[])[] : [BlindRsaTokenFormat.TokenType], .. _voprfChecker is null ? (ushort[])[] : [VoprfTokenFormat.TokenType]];

    /// <summary>The key ID events name for a token type: that type's key when the origin has it, else the first key it has.</summary>
    internal byte[] KeyIdFor(ushort tokenType) =>
        tokenType == VoprfTokenFormat.TokenType && VoprfKey is not null || TokenKey is null
            ? VoprfKey!.KeyId.ToArray()
            : TokenKey.KeyId.ToArray();

    internal string FormatChallenge(ushort tokenType, TokenChallenge challenge) =>
        tokenType == VoprfTokenFormat.TokenType ? PrivateTokenHeaders.FormatChallenge(challenge, VoprfKey!) : PrivateTokenHeaders.FormatChallenge(challenge, TokenKey!);

    // A token names its own type: a served type is judged by its checker, anything else by the first checker the origin has.
    internal TokenCheckResult Check(ReadOnlySpan<byte> tokenBytes, IReadOnlyDictionary<ushort, TokenChallenge> challenges)
    {
        var tokenType = tokenBytes.Length >= sizeof(ushort) ? BinaryPrimitives.ReadUInt16BigEndian(tokenBytes) : (ushort)0;
        if (_voprfChecker is not null && (tokenType == VoprfTokenFormat.TokenType || _checker is null))
        {
            return _voprfChecker.Check(tokenBytes, challenges[VoprfTokenFormat.TokenType]);
        }

        return _checker!.Check(tokenBytes, challenges[BlindRsaTokenFormat.TokenType]);
    }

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
