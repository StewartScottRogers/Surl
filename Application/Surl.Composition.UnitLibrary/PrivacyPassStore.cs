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
    private readonly TokenKey _tokenKey;
    private readonly string? _issuerName;
    private readonly PrivacyPassSpentTokens _spent;
    private readonly IPrivacyPassRandom _random;
    private readonly ISurlEventPublisher _events;

    internal PrivacyPassStore(PrivacyPassComposed composed, IPrivacyPassRandom random, ISurlEventPublisher events)
    {
        _issuer = composed.Issuer;
        _tokenKey = composed.Origin?.TokenKey ?? composed.Issuer!.Issuer.TokenKey;
        _issuerName = composed.Origin?.IssuerName;
        _spent = composed.Origin?.SpentTokens ?? new PrivacyPassSpentTokens();
        _random = random;
        _events = events;
    }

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
        writer.Number("token_type", 2);
        writer.Text("key_id", Convert.ToHexString(_tokenKey.KeyId));
        writer.Text("token_key", _tokenKey.EncodeBase64Url());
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
        var path = values.Text("path")!;
        var host = values.Text("host")!;
        if (!path.StartsWith('/') || path.IndexOfAny(['?', '#', ' ', '\\']) >= 0)
        {
            throw new ArgumentException("path must be an absolute path with no query or fragment.");
        }

        if (!TokenChallengeBuilder.TryBuild(_issuerName ?? host, path, host, out var challenge))
        {
            throw new ArgumentException("host must be a server name, with an optional port.");
        }

        var nonce = values.Text("nonce") is { } given ? ReadNonceBytes(given) : DrawBytes(BlindRsaTokenFormat.HashLength);
        var requester = new PrivacyPassTokenRequester(_random);

        // The blinding inverse 1 leaves the message unblinded: the issuer signs what it would sign for any client, and nothing is posted.
        var pending = requester.BeginIssuance(challenge!, issuer.Issuer.TokenKey, nonce, DrawBytes(SaltLength), BigInteger.One);
        issuer.Issuer.Issue(pending.Request.Encode(), out var response);
        _ = requester.TryFinishIssuance(pending, response, out var token);

        writer.Text("authorization", PrivateTokenHeaders.FormatAuthorization(token!));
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
