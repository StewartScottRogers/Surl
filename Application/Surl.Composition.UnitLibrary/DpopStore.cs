using Surl.Composition.Stores;
using Surl.Dpop;
using Surl.Protocol.Abstractions;
using Surl.Protocol.Http;

namespace Surl.Composition;

/// <summary>
/// The <c>dpop</c> store (ADR-0223 decision 7, BL-2823): the <c>jti</c> values of the proofs the HTTP server took, each as its SHA-256, and the
/// resource server's nonces. <c>read_state</c> and <c>list_proofs</c> read, <c>forget_proof</c> lets one proof be sent again, <c>rotate_nonce</c>
/// ends the current nonce and <c>clear</c> empties the set. A reset empties the set, drops the current nonces and starts each nonce stream over,
/// so a seeded test gets the same nonces again; a snapshot keeps the set, the current nonces and each stream's position and a restore brings
/// them back. The options are configuration and no reset changes them. No operation or event returns a nonce, a proof or a token. Changes are
/// <c>Written</c> and <c>Deleted</c> named <c>proofs/&lt;count&gt;</c> (the <c>Written</c> one is published by the HTTP server when it remembers a
/// proof), <c>Reset</c> and <c>Restored</c>.
/// </summary>
internal sealed class DpopStore(DpopRequirement requirement, ISurlEventPublisher events)
{
    private const int JtiHashLength = 64;

    private static readonly StoreName Name = DpopRequirement.StoreName;

    /// <summary>The store as <see cref="DelegateStoreAdapter"/> that resets, snapshots and restores the replay set and the nonces.</summary>
    internal DelegateStoreAdapter ToStore() =>
        new(
            Name,
            _ =>
            {
                Discard(StoreChange.Reset);

                return Task.CompletedTask;
            },
            (_, _) =>
            {
                var proofs = requirement.ReplaySet.Entries();
                var nonces = requirement.Nonces?.Capture();

                return Task.FromResult(new TakenSnapshot(
                    Name,
                    proofs.Count * (long)JtiHashLength,
                    _ =>
                    {
                        requirement.ReplaySet.Replace(proofs);
                        if (nonces is not null)
                        {
                            requirement.Nonces!.Restore(nonces);
                        }

                        events.Publish(new StoreChangedEvent(Name, StoreChange.Restored, Name.Text, null, null));

                        return Task.CompletedTask;
                    }));
            })
        {
            Operations = Operations(),
            Subject = requirement.ReplaySet,
        };

    private StoreOperation[] Operations() =>
    [
        new(
            "read_state",
            StoreOperationKind.Read,
            "Reads whether nonces are on, the nonce lifetime in seconds, the iat window in seconds, the allowed algorithms, how many proofs are remembered and how many nonces were issued. Never a nonce.",
            [],
            (_, writer, cancellationToken) => Run(cancellationToken, () => ReadState(writer))),
        new(
            "list_proofs",
            StoreOperationKind.List,
            "Lists the remembered proofs oldest first: the SHA-256 of each jti as hexadecimal, when it expires and the thumbprint of its key, and how many.",
            [],
            (_, writer, cancellationToken) => Run(cancellationToken, () => ListProofs(writer))),
        new(
            "forget_proof",
            StoreOperationKind.Seed,
            "Forgets one remembered proof, so a proof with that jti is taken again. Refused when the hash is not remembered.",
            [new StoreArgument("jti_hash", StoreArgumentType.Text, true, "The SHA-256 of the jti as 64 hexadecimal digits, as list_proofs shows it.")],
            (values, _, cancellationToken) => Run(cancellationToken, () => ForgetProof(values))),
        new(
            "rotate_nonce",
            StoreOperationKind.Seed,
            "Ends the resource server's current nonce at once, so the next proof gets use_dpop_nonce with a new one. Refused when nonces are off.",
            [],
            (_, _, cancellationToken) => Run(cancellationToken, RotateNonce)),
        new(
            "clear",
            StoreOperationKind.Seed,
            "Empties the replay set. Publishes reset.",
            [],
            (_, _, cancellationToken) => Run(cancellationToken, () => Empty(StoreChange.Reset))),
    ];

    private void Discard(StoreChange change)
    {
        requirement.Nonces?.Reset();
        Empty(change);
    }

    private void Empty(StoreChange change)
    {
        requirement.ReplaySet.Clear();
        events.Publish(new StoreChangedEvent(Name, change, Name.Text, null, null));
    }

    // What the store refuses is its own refusal, in fixed words; none carries a nonce, a proof or a token.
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

    private void ReadState(IStoreResultWriter writer)
    {
        writer.Flag("nonces_on", requirement.Nonces is not null);
        writer.Number("nonce_lifetime_seconds", (long)(requirement.Nonces?.Lifetime.TotalSeconds ?? 0));
        writer.Number("iat_window_seconds", (long)requirement.Policy.IatWindow.TotalSeconds);
        writer.Text("algorithms", requirement.Policy.AlgsParameter);
        writer.Number("proofs_remembered", requirement.ReplaySet.Count);
        writer.Number("nonces_issued", requirement.Nonces?.IssuedCount ?? 0);
    }

    private void ListProofs(IStoreResultWriter writer)
    {
        var proofs = requirement.ReplaySet.Entries();
        writer.Number("count", proofs.Count);
        writer.BeginList("proofs");
        foreach (var proof in proofs)
        {
            writer.BeginItem();
            writer.Text("jti_hash", proof.JtiHash);
            writer.Text("expires_at", proof.ExpiresAt.ToString("O", System.Globalization.CultureInfo.InvariantCulture));
            writer.Text("thumbprint", proof.Thumbprint);
            writer.EndItem();
        }

        writer.EndList();
    }

    private void ForgetProof(StoreArgumentValues values)
    {
        var hash = values.Text("jti_hash")!;
        if (hash.Length != JtiHashLength || !hash.All(char.IsAsciiHexDigit))
        {
            throw new ArgumentException("jti_hash must be 64 hexadecimal digits.");
        }

        if (!requirement.ReplaySet.Forget(hash))
        {
            throw new ArgumentException("That proof is not remembered.");
        }

        events.Publish(new StoreChangedEvent(Name, StoreChange.Deleted, $"proofs/{requirement.ReplaySet.Count}", null, null));
    }

    private void RotateNonce()
    {
        var nonces = requirement.Nonces ?? throw new ArgumentException("Nonces are off, so there is no nonce to end.");
        nonces.Rotate(DpopNonceLabel.ResourceServer);
    }
}
