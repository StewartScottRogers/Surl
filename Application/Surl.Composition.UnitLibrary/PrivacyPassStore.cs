using System.Numerics;
using Surl.Composition.Stores;
using Surl.PrivacyPass;
using Surl.Protocol.Abstractions;
using Surl.Protocol.Http;

namespace Surl.Composition;

/// <summary>
/// The <c>privacy_pass</c> store (ADR-0224 decision 6 item 1, BL-2810): the spent nonces of the instance's origin, with the issuer's key
/// to read and to mint tokens with. The ADR names it <c>privacy-pass</c>, but a store name has no hyphen, so it is <c>privacy_pass</c>.
/// <c>read_key</c> and <c>list_spent</c> read, <c>forget_spent</c> lets one token be spent again, <c>mint_token</c> makes a token the origin
/// accepts once and <c>clear</c> empties the set. A reset empties the set, a snapshot keeps it and a restore brings it back; none touches
/// the key, which is configuration. The private key and every nonce stay out of events: a nonce becomes visible only through
/// <c>list_spent</c>. Changes are <c>Written</c> and <c>Deleted</c> named <c>spent/&lt;count&gt;</c> (published by the origin for a spent token),
/// <c>Reset</c> and <c>Restored</c>.
/// </summary>
internal sealed class PrivacyPassStore
{
    private const int NonceHexLength = 64;

    private static readonly StoreName Name = PrivacyPassOriginRequirement.StoreName;

    private readonly PrivacyPassIssuerEndpoint? _issuer;
    private readonly TokenKey? _tokenKey;
    private readonly VoprfTokenKey? _voprfKey;
    private readonly string? _issuerName;
    private readonly PrivacyPassSpentTokens _spent;
    private readonly IPrivacyPassRandom _random;
    private readonly ISurlEventPublisher _events;

    internal PrivacyPassStore(PrivacyPassComposed composed, IPrivacyPassRandom random, ISurlEventPublisher events)
    {
        _issuer = composed.Issuer;
        (_tokenKey, _voprfKey) = KeysOf(composed);
        _issuerName = composed.Origin?.IssuerName;
        _spent = composed.Origin?.SpentTokens ?? new PrivacyPassSpentTokens();
        _random = random;
        _events = events;
    }

    // What the origin trusts, else (an issuer alone, since the store exists only for one of the two) what the issuer signs with, for each type.
    private static (TokenKey? TokenKey, VoprfTokenKey? VoprfKey) KeysOf(PrivacyPassComposed composed) =>
        composed.Origin is { } origin
            ? (origin.TokenKey, origin.VoprfKey)
            : (composed.Issuer!.Issuer?.TokenKey, composed.Issuer.VoprfIssuer?.TokenKey);

    /// <summary>The store as <see cref="DelegateStoreAdapter"/> that resets, snapshots and restores the spent set.</summary>
    internal DelegateStoreAdapter ToStore() =>
        new(
            Name,
            _ =>
            {
                Empty(StoreChange.Reset);

                return Task.CompletedTask;
            },
            (_, _) =>
            {
                var nonces = _spent.Nonces();

                return Task.FromResult(new TakenSnapshot(
                    Name,
                    nonces.Count * (long)NonceHexLength,
                    _ =>
                    {
                        _spent.Replace(nonces);
                        _events.Publish(new StoreChangedEvent(Name, StoreChange.Restored, Name.Text, null, null));

                        return Task.CompletedTask;
                    }));
            })
        {
            Operations = Operations(),
            Subject = _spent,
        };

    private StoreOperation[] Operations() =>
    [
        new(
            "read_key",
            StoreOperationKind.Read,
            "Reads the token key the origin trusts: its type, its key ID (64 hexadecimal digits) and the key as base64url, all public.",
            [],
            (_, writer, cancellationToken) => Run(cancellationToken, () => ReadKey(writer))),
        new(
            "list_spent",
            StoreOperationKind.List,
            "Lists the nonces of the tokens already spent as hexadecimal, oldest first, and how many.",
            [],
            (_, writer, cancellationToken) => Run(cancellationToken, () => ListSpent(writer))),
        new(
            "forget_spent",
            StoreOperationKind.Seed,
            "Forgets one spent nonce, so its token can be spent again. Refused when the nonce is not spent.",
            [new StoreArgument("nonce", StoreArgumentType.Text, true, "The nonce as 64 hexadecimal digits.")],
            (values, _, cancellationToken) => Run(cancellationToken, () => ForgetSpent(values))),
        new(
            "mint_token",
            StoreOperationKind.Read,
            "Mints an Authorization field value the origin accepts once for a path, signed with the issuer's key with no HTTP exchange. Refused unless this instance is an issuer. Nothing is spent until a request carries it.",
            [
                new StoreArgument("path", StoreArgumentType.Text, true, "The chosen path the token is for: absolute, no query or fragment."),
                new StoreArgument("host", StoreArgumentType.Text, true, "The Host the client will send (an authority such as 127.0.0.1:8080): the challenge names it, so a token is good only there."),
                new StoreArgument("nonce", StoreArgumentType.Text, false, "The nonce as 64 hexadecimal digits; random, or repeatable under --privacy-pass-seed, when not given."),
                new StoreArgument("type", StoreArgumentType.Integer, false, "The token type, 1 (private verification) or 2 (blind RSA); the first type the issuer serves, 2 before 1, when not given."),
            ],
            (values, writer, cancellationToken) => Run(cancellationToken, () => MintToken(values, writer))),
        new(
            "clear",
            StoreOperationKind.Seed,
            "Empties the spent set. Publishes reset.",
            [],
            (_, _, cancellationToken) => Run(cancellationToken, () => Empty(StoreChange.Reset))),
    ];

    private void Empty(StoreChange change)
    {
        _spent.Clear();
        _events.Publish(new StoreChangedEvent(Name, change, Name.Text, null, null));
    }

    // What the store refuses is its own refusal, in fixed words; none carries a nonce, a token or a key.
    private static Task Run(CancellationToken cancellationToken, Action run)
    {
        cancellationToken.ThrowIfCancellationRequested();
        try
        {
            run();

            return Task.CompletedTask;
        }
        catch (ArgumentException refusal)
        {
            throw new StoreOperationRefusedException(refusal.Message);
        }
    }

    private void ReadKey(IStoreResultWriter writer)
    {
        if (_tokenKey is not null)
        {
            writer.Number("token_type", 2);
            writer.Text("key_id", Convert.ToHexString(_tokenKey.KeyId));
            writer.Text("token_key", _tokenKey.EncodeBase64Url());
        }

        if (_voprfKey is not null)
        {
            writer.Number("voprf_token_type", VoprfTokenFormat.TokenType);
            writer.Text("voprf_key_id", Convert.ToHexString(_voprfKey.KeyId));
            writer.Text("voprf_token_key", _voprfKey.EncodeBase64Url());
        }
    }

    private void ListSpent(IStoreResultWriter writer)
    {
        var nonces = _spent.Nonces();
        writer.Number("count", nonces.Count);
        writer.BeginList("spent");
        foreach (var nonce in nonces)
        {
            writer.BeginItem();
            writer.Text("nonce", nonce);
            writer.EndItem();
        }

        writer.EndList();
    }

    private void ForgetSpent(StoreArgumentValues values)
    {
        if (!_spent.Forget(ReadNonce(values.Text("nonce")!)))
        {
            throw new ArgumentException("That nonce is not spent.");
        }

        _events.Publish(new StoreChangedEvent(Name, StoreChange.Deleted, $"spent/{_spent.Count}", null, null));
    }

    private void MintToken(StoreArgumentValues values, IStoreResultWriter writer)
    {
        var issuer = _issuer ?? throw new ArgumentException("This instance is not a Privacy Pass issuer, so it holds no key to sign with.");
        var type = ReadType(values.Integer("type"), issuer);
        var path = values.Text("path")!;
        var host = values.Text("host")!;
        if (!path.StartsWith('/') || path.IndexOfAny(['?', '#', ' ', '\\']) >= 0)
        {
            throw new ArgumentException("path must be an absolute path with no query or fragment.");
        }

        if (!TokenChallengeBuilder.TryBuild((ushort)type, _issuerName ?? host, path, host, out var challenge))
        {
            throw new ArgumentException("host must be a server name, with an optional port.");
        }

        var nonce = values.Text("nonce") is { } given ? ReadNonceBytes(given) : DrawBytes(BlindRsaTokenFormat.HashLength);
        var requester = new PrivacyPassTokenRequester(_random);
        if (type == VoprfTokenFormat.TokenType)
        {
            writer.Text("authorization", MintVoprfToken(requester, issuer.VoprfIssuer!, challenge!, nonce));

            return;
        }

        // The blinding inverse 1 leaves the message unblinded: the issuer signs what it would sign for any client, and nothing is posted.
        var pending = requester.BeginIssuance(challenge!, issuer.Issuer!.TokenKey, nonce, DrawBytes(SaltLength), BigInteger.One);
        issuer.Issuer.Issue(pending.Request.Encode(), out var response);
        _ = requester.TryFinishIssuance(pending, response, out var token);

        writer.Text("authorization", PrivateTokenHeaders.FormatAuthorization(token!));
    }

    // The type asked for, else the first type the issuer serves (2 before 1); a type the issuer does not serve is refused.
    private static ushort ReadType(long? asked, PrivacyPassIssuerEndpoint issuer)
    {
        var type = asked ?? (issuer.Issuer is null ? VoprfTokenFormat.TokenType : BlindRsaTokenFormat.TokenType);
        var served = type switch
        {
            BlindRsaTokenFormat.TokenType => issuer.Issuer is not null,
            VoprfTokenFormat.TokenType => issuer.VoprfIssuer is not null,
            _ => throw new ArgumentException("type must be 1 or 2."),
        };

        return served ? (ushort)type : throw new ArgumentException("This instance does not issue tokens of that type.");
    }

    private string MintVoprfToken(PrivacyPassTokenRequester requester, VoprfTokenIssuer issuer, TokenChallenge challenge, byte[] nonce)
    {
        var pending = requester.BeginVoprfIssuance(challenge, issuer.TokenKey, nonce, null);
        issuer.Issue(pending.Request.Encode(), out var response);
        _ = requester.TryFinishVoprfIssuance(pending, response, out var token);

        return PrivateTokenHeaders.FormatAuthorization(token!);
    }

    private byte[] DrawBytes(int length)
    {
        var bytes = new byte[length];
        _random.NextBytes(bytes);

        return bytes;
    }

    private static string ReadNonce(string text) =>
        Convert.ToHexString(ReadNonceBytes(text));

    private static byte[] ReadNonceBytes(string text)
    {
        if (text.Length != NonceHexLength)
        {
            throw new ArgumentException("nonce must be 64 hexadecimal digits.");
        }

        try
        {
            return Convert.FromHexString(text);
        }
        catch (FormatException)
        {
            throw new ArgumentException("nonce must be 64 hexadecimal digits.");
        }
    }

    private const int SaltLength = 48;
}
