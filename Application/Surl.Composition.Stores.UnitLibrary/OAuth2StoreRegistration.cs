using Surl.Core;
using Surl.OpenIdProvider;
using Surl.Protocol.Abstractions;
using OpenIdProviderHost = Surl.OpenIdProvider.OpenIdProvider;

namespace Surl.Composition.Stores;

/// <summary>
/// Joins the OAuth 2.0 provider's clients and issued tokens to whole-instance reset, snapshot and restore and describes their
/// operations as data (ADR-0211, decision 6): the <c>oauth2</c> store, held by an instance that has a provider. Its operations
/// reach every host through the generic store operations. No operation, event or snapshot ever carries a client secret or a
/// token value: a client is listed by id, a token by id, and a snapshot holds only SHA-256 hashes.
/// </summary>
public static class OAuth2StoreRegistration
{
    /// <summary>The store's name, <c>oauth2</c>.</summary>
    public static StoreName Name { get; } = new("oauth2");

    /// <summary>
    /// Describes the operations of <paramref name="provider"/>: <c>add_client</c>, <c>remove_client</c>, <c>issue_token</c> and
    /// <c>revoke_token</c> (seed), <c>list_clients</c> and <c>list_tokens</c>.
    /// </summary>
    /// <param name="provider">The provider whose clients and tokens the operations run against.</param>
    /// <returns>The operations.</returns>
    public static IReadOnlyList<StoreOperation> Operations(OpenIdProviderHost provider) =>
        [
            .. ClientAndTokenOperations(provider),
            .. provider.Codes is { } codes ? CodeOperations(codes) : [],
            .. provider.Devices is { } devices ? DeviceOperations(devices) : [],
            .. provider.RefreshTokens is { } refreshTokens ? RefreshTokenOperations(refreshTokens) : [],
        ];

    private static StoreOperation[] CodeOperations(OAuth2CodeBook codes) =>
    [
        new(
            "list_codes",
            StoreOperationKind.List,
            "Lists the authorization codes issued, by id, with whether each is pending, used or expired: never a code.",
            [],
            (_, writer, _) => WriteCodes(codes.List(), writer)),
    ];

    private static StoreOperation[] RefreshTokenOperations(OAuth2RefreshTokenBook refreshTokens) =>
    [
        new(
            "revoke_refresh_token",
            StoreOperationKind.Seed,
            "Revokes a refresh token by its id, so it can no longer be redeemed.",
            [new StoreArgument("id", StoreArgumentType.Text, true, "The refresh token's id, as the store's events name it (refresh-1).")],
            (values, _, cancellationToken) => RefuseOrRun(cancellationToken, () => RevokeRefreshToken(refreshTokens, values))),
    ];

    private static StoreOperation[] DeviceOperations(OAuth2DeviceCodeBook devices) =>
    [
        new(
            "list_device_codes",
            StoreOperationKind.List,
            "Lists the device codes issued, by user code: never a device code.",
            [],
            (_, writer, _) => WriteDeviceCodes(devices.List(), writer)),
        new(
            "approve_device",
            StoreOperationKind.Seed,
            "Approves a device code by its user code, so the client's next poll gets tokens for the account.",
            [
                new StoreArgument("user_code", StoreArgumentType.Text, true, "The user code the device authorization request answered, such as WDJB-MJHT; case and the hyphen do not matter."),
                new StoreArgument("account", StoreArgumentType.Text, false, "The user the tokens stand for; the client that asked when not given."),
            ],
            (values, _, cancellationToken) => RefuseOrRun(cancellationToken, () => DecideDevice(devices, values, approve: true))),
        new(
            "deny_device",
            StoreOperationKind.Seed,
            "Denies a device code by its user code, so the client's next poll gets access_denied.",
            [new StoreArgument("user_code", StoreArgumentType.Text, true, "The user code the device authorization request answered.")],
            (values, _, cancellationToken) => RefuseOrRun(cancellationToken, () => DecideDevice(devices, values, approve: false))),
    ];

    private static StoreOperation[] ClientAndTokenOperations(OpenIdProviderHost provider) =>
    [
        new(
            "add_client",
            StoreOperationKind.Seed,
            "Adds a client that may ask the token endpoint for a token with client credentials; only the SHA-256 of its secret is kept.",
            [
                new StoreArgument("id", StoreArgumentType.Text, true, "The client id."),
                new StoreArgument("secret", StoreArgumentType.Text, true, "The client's secret; never listed and never published."),
            ],
            (values, _, cancellationToken) => RefuseOrRun(cancellationToken, () => AddClient(provider, values))),
        new(
            "remove_client",
            StoreOperationKind.Seed,
            "Removes a client, so it can no longer get a token; the tokens it holds stay until they expire or are revoked.",
            [new StoreArgument("id", StoreArgumentType.Text, true, "The client id.")],
            (values, _, cancellationToken) => RefuseOrRun(cancellationToken, () => RemoveClient(provider, values))),
        new(
            "list_clients",
            StoreOperationKind.List,
            "Lists the ids of the clients, never a secret.",
            [],
            (_, writer, _) => WriteClients(provider.Clients.Ids(), writer)),
        new(
            "issue_token",
            StoreOperationKind.Seed,
            "Puts a token into the provider as if the token endpoint had issued it, so a test can use a known token; only the SHA-256 of its value is kept.",
            [
                new StoreArgument("client", StoreArgumentType.Text, true, "The client the token is for."),
                new StoreArgument("subject", StoreArgumentType.Text, false, "Who the token stands for; the client when not given."),
                new StoreArgument("scope", StoreArgumentType.Text, false, "The scope granted; none when not given."),
                new StoreArgument("value", StoreArgumentType.Text, false, "The token's value, which the test presents as a Bearer token; a random one nobody can read when not given."),
                new StoreArgument("lifetime_seconds", StoreArgumentType.Integer, false, "The lifetime in seconds, 1 to 31536000; 3600 when not given."),
                new StoreArgument("jkt", StoreArgumentType.Text, false, "The RFC 7638 thumbprint of the DPoP key the token is bound to (43 base64url characters), so a test builds only the proof; unbound when not given."),
            ],
            (values, _, cancellationToken) => RefuseOrRun(cancellationToken, () => IssueToken(provider, values))),
        new(
            "revoke_token",
            StoreOperationKind.Seed,
            "Revokes a token by its id, so the provider no longer honours it.",
            [new StoreArgument("id", StoreArgumentType.Text, true, "The token's id, as list_tokens gives it.")],
            (values, _, cancellationToken) => RefuseOrRun(cancellationToken, () => RevokeToken(provider, values))),
        new(
            "list_tokens",
            StoreOperationKind.List,
            "Lists the tokens issued, expired and revoked ones included, by id: never a value.",
            [],
            (_, writer, _) => WriteTokens(provider.Tokens.Snapshot().Tokens, writer)),
    ];

    /// <summary>
    /// Builds the store that resets, snapshots and restores the clients and tokens of <paramref name="provider"/>, and publishes
    /// every change to them on <paramref name="events"/>.
    /// </summary>
    /// <param name="provider">The instance's provider.</param>
    /// <param name="events">Where the store's changes are published.</param>
    /// <returns>The store, which also describes the operations.</returns>
    public static DelegateStoreAdapter For(OpenIdProviderHost provider, SurlEventStream events)
    {
        provider.Clients.Changed += change => PublishChange(events, change);
        provider.Tokens.Changed += change => PublishChange(events, change);
        if (provider.Codes is { } codeBook)
        {
            codeBook.Changed += change => PublishChange(events, change);
        }

        if (provider.Devices is { } devices)
        {
            devices.Changed += change => PublishChange(events, change);
        }

        PublishRefreshTokenChanges(provider, events);

        return new DelegateStoreAdapter(
            Name,
            _ =>
            {
                provider.Clients.Reset();
                provider.Tokens.Reset();
                provider.Codes?.Reset();
                provider.Devices?.Reset();
                provider.RefreshTokens?.Reset();
                events.Publish(new StoreChangedEvent(Name, StoreChange.Reset, string.Empty, null, null));
                return Task.CompletedTask;
            },
            (_, _) =>
            {
                var clients = provider.Clients.Snapshot();
                var tokens = provider.Tokens.Snapshot();
                var codes = provider.Codes?.Snapshot();
                var refreshes = provider.RefreshTokens?.Snapshot();
                return Task.FromResult(new TakenSnapshot(
                    Name,
                    CountBytes(clients, tokens, codes) + CountRefreshTokenBytes(refreshes),
                    _ =>
                    {
                        provider.Clients.Restore(clients);
                        provider.Tokens.Restore(tokens);
                        if (codes is not null)
                        {
                            provider.Codes!.Restore(codes);
                        }

                        RestoreRefreshTokens(provider, refreshes);

                        events.Publish(new StoreChangedEvent(Name, StoreChange.Restored, string.Empty, null, null));
                        return Task.CompletedTask;
                    }));
            })
        {
            Operations = Operations(provider),
            Subject = provider,
        };
    }

    private static void PublishChange(SurlEventStream events, OAuth2BookChange change) =>
        events.Publish(new StoreChangedEvent(
            Name,
            change.Kind == OAuth2BookChangeKind.Written ? StoreChange.Written : StoreChange.Deleted,
            change.Name,
            null,
            change.ExchangeId));

    // What the snapshot keeps alive, counted as the characters of every id, hash, subject and scope it holds.
    private static long CountBytes(OAuth2ClientBookSnapshot clients, OAuth2TokenBookSnapshot tokens, OAuth2CodeBookSnapshot? codes) =>
        clients.Clients.Sum(client => (long)client.Id.Length + client.SecretSha256.Length)
        + tokens.Tokens.Sum(token => (long)token.Id.Length + token.ValueSha256.Length + token.ClientId.Length + token.Subject.Length + (token.Scope?.Length ?? 0))
        + (codes?.Codes.Sum(code => (long)code.Id.Length + code.ValueSha256.Length + code.Issue.ClientId.Length + code.Issue.Subject.Length + (code.Issue.Scope?.Length ?? 0)) ?? 0);

    private static long CountRefreshTokenBytes(OAuth2RefreshTokenBookSnapshot? refreshes) =>
        refreshes?.RefreshTokens.Sum(token => (long)token.Id.Length + token.ValueSha256.Length + token.ClientId.Length + token.Subject.Length + (token.Scope?.Length ?? 0)) ?? 0;

    private static void PublishRefreshTokenChanges(OpenIdProviderHost provider, SurlEventStream events)
    {
        if (provider.RefreshTokens is { } refreshTokens)
        {
            refreshTokens.Changed += change => PublishChange(events, change);
        }
    }

    private static void RestoreRefreshTokens(OpenIdProviderHost provider, OAuth2RefreshTokenBookSnapshot? refreshes)
    {
        if (refreshes is not null)
        {
            provider.RefreshTokens!.Restore(refreshes);
        }
    }

    private static void AddClient(OpenIdProviderHost provider, StoreArgumentValues values)
    {
        var id = values.Text("id")!;
        var secret = values.Text("secret")!;
        if (id.Length == 0 || secret.Length == 0)
        {
            throw new ArgumentException("A client needs an id and a secret that are not empty.");
        }

        if (!provider.Clients.Add(id, secret))
        {
            throw new ArgumentException($"A client with the id {id} is already held.");
        }
    }

    private static void RemoveClient(OpenIdProviderHost provider, StoreArgumentValues values)
    {
        var id = values.Text("id")!;
        if (!provider.Clients.Remove(id))
        {
            throw new ArgumentException($"There is no client with the id {id}.");
        }
    }

    private static void IssueToken(OpenIdProviderHost provider, StoreArgumentValues values)
    {
        var client = values.Text("client")!;
        var lifetime = values.Integer("lifetime_seconds") ?? DefaultLifetimeSeconds;
        if (lifetime is < 1 or > MaxLifetimeSeconds)
        {
            throw new ArgumentException($"lifetime_seconds must be 1 to {MaxLifetimeSeconds}.");
        }

        var subject = values.Text("subject") ?? client;
        var scope = values.Text("scope");
        var keyThumbprint = values.Text("jkt");
        if (keyThumbprint is not null && !IsThumbprint(keyThumbprint))
        {
            throw new ArgumentException("jkt must be 43 base64url characters, an RFC 7638 SHA-256 thumbprint.");
        }

        if (values.Text("value") is { } value)
        {
            provider.Tokens.Seed(value, client, subject, scope, (int)lifetime, keyThumbprint);
        }
        else
        {
            provider.Tokens.Issue(client, subject, scope, (int)lifetime, keyThumbprint);
        }
    }

    private static bool IsThumbprint(string text) =>
        text.Length == 43 && text.All(character => char.IsAsciiLetterOrDigit(character) || character is '-' or '_');

    private static void RevokeToken(OpenIdProviderHost provider, StoreArgumentValues values)
    {
        var id = values.Text("id")!;
        if (!provider.Tokens.Revoke(id))
        {
            throw new ArgumentException($"There is no token with the id {id}.");
        }
    }

    private static void RevokeRefreshToken(OAuth2RefreshTokenBook refreshTokens, StoreArgumentValues values)
    {
        var id = values.Text("id")!;
        if (!refreshTokens.Revoke(id))
        {
            throw new ArgumentException($"There is no refresh token with the id {id}.");
        }
    }

    // A refusal says what is wrong and never names the user code, which is a secret of the flow.
    private static void DecideDevice(OAuth2DeviceCodeBook devices, StoreArgumentValues values, bool approve)
    {
        var outcome = devices.Decide(values.Text("user_code")!, approve, approve ? values.Text("account") : null);
        if (outcome == OAuth2DeviceDecisionOutcome.UnknownUserCode)
        {
            throw new ArgumentException("There is no device code with that user code.");
        }

        if (outcome == OAuth2DeviceDecisionOutcome.NotPending)
        {
            throw new ArgumentException("The device code is no longer pending: it was decided, collected or expired.");
        }
    }

    private const long DefaultLifetimeSeconds = 3600;
    private const long MaxLifetimeSeconds = 31536000;

    // An argument the books cannot hold is the store's own refusal, in the text above, never with a secret in it.
    private static Task RefuseOrRun(CancellationToken cancellationToken, Action run)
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

    private static Task WriteClients(IReadOnlyList<string> ids, IStoreResultWriter writer)
    {
        writer.BeginList("clients");
        foreach (var id in ids)
        {
            writer.BeginItem();
            writer.Text("id", id);
            writer.EndItem();
        }

        writer.EndList();
        return Task.CompletedTask;
    }

    private static Task WriteCodes(IReadOnlyList<OAuth2CodeSummary> codes, IStoreResultWriter writer)
    {
        writer.BeginList("codes");
        foreach (var code in codes)
        {
            writer.BeginItem();
            writer.Text("id", code.Id);
            writer.Text("client", code.ClientId);
            writer.Text("subject", code.Subject);
            writer.Text("scope", code.Scope);
            writer.Text("state", code.State.ToString().ToLowerInvariant());
            writer.EndItem();
        }

        writer.EndList();
        return Task.CompletedTask;
    }

    private static Task WriteDeviceCodes(IReadOnlyList<OAuth2DeviceCodeSummary> codes, IStoreResultWriter writer)
    {
        writer.BeginList("device_codes");
        foreach (var code in codes)
        {
            writer.BeginItem();
            writer.Text("user_code", code.UserCode);
            writer.Text("client", code.ClientId);
            writer.Text("scope", code.Scope);
            writer.Text("state", code.State.ToString().ToLowerInvariant());
            writer.Text("account", code.Subject);
            writer.EndItem();
        }

        writer.EndList();
        return Task.CompletedTask;
    }

    private static Task WriteTokens(IReadOnlyList<OAuth2TokenRecord> tokens, IStoreResultWriter writer)
    {
        writer.BeginList("tokens");
        foreach (var token in tokens)
        {
            writer.BeginItem();
            writer.Text("id", token.Id);
            writer.Text("client", token.ClientId);
            writer.Text("subject", token.Subject);
            writer.Text("scope", token.Scope);
            writer.Number("remaining_seconds", token.RemainingSeconds);
            writer.Flag("revoked", token.IsRevoked);
            if (token.KeyThumbprint is not null)
            {
                writer.Text("jkt", token.KeyThumbprint);
            }
            writer.EndItem();
        }

        writer.EndList();
        return Task.CompletedTask;
    }
}
