using Surl.Composition;
using Surl.Composition.Stores;
using Surl.Protocol.Abstractions;

namespace Surl.Api;

/// <summary>
/// An opaque, in-memory snapshot of stores a <see cref="SurlServer"/> holds, each named by a
/// store name, listed in <see cref="StoreNames"/> (the built-in ones also in <see cref="Stores"/>): every store the server holds when taken by
/// <see cref="SurlServer.SnapshotAsync(CancellationToken)"/>, or the named ones alone when taken by
/// <see cref="SurlServer.SnapshotAsync(IReadOnlyCollection{StoreKind}, CancellationToken)"/> (ADR-0195). It is given
/// back, whole by <see cref="SurlServer.RestoreAsync(SurlSnapshot, CancellationToken)"/> or some of its stores by
/// <see cref="SurlServer.RestoreAsync(SurlSnapshot, IReadOnlyCollection{StoreKind}, CancellationToken)"/>, on the same
/// server only (ADR-0124, decision 3). Which stores a server holds depends on how it was started.
/// <para>
/// A restore puts back only what the snapshot copied. No open or staged object upload (S3, Azure Storage, Google
/// Cloud Storage, OCI), OCI registry token, or MCP server OAuth state or HTTP session is copied: a restore of
/// <see cref="StoreKind.Uploads"/> discards each upload there is when it runs, even one that began before the snapshot
/// was taken, with the Azure Storage server's remembered committed block lists, and a restore of
/// <see cref="StoreKind.Sessions"/> likewise revokes each token and ends the MCP state, and discards the MQTT 5
/// brokers' pending Wills, queued deliveries and unacknowledged publishes. A restore of
/// <see cref="StoreKind.Producers"/> drops every Kafka consumer group. A restore that leaves one of these stores out
/// leaves its state as it was.
/// </para>
/// <para>
/// Accounts, proxy accounts and TLS-SRP accounts are copied, though they add nothing to <see cref="ByteCount"/>. A
/// TLS-SRP account is held as its user name, salt, group and verifier, never its password. Each account and proxy
/// account is held with the SHA-256 of its password and, when it is named, the credentials the server derived from the
/// password, some of which are the password's bytes (its UTF-8 bytes, and the bytes a base64 password decodes to), so a
/// snapshot holds secrets: treat it as holding every named account's password. The empty-name Bearer-token account is
/// held as the SHA-256 of its token only (ADR-0132, amendment 3).
/// </para>
/// </summary>
public sealed class SurlSnapshot
{
    internal SurlSnapshot(SurlServer owner, ComposedSnapshot composedSnapshot)
    {
        Owner = owner;
        ComposedSnapshot = composedSnapshot;
    }

    /// <summary>
    /// The built-in stores the snapshot holds, in the order they were taken, that of
    /// <see cref="SurlServer.ResetAsync(CancellationToken)"/>.
    /// </summary>
    public IReadOnlyList<StoreKind> Stores => ComposedSnapshot.Stores;

    /// <summary>
    /// Every store the snapshot holds, built-in or not, in the order they were taken. <see cref="Stores"/> lists
    /// only the built-in ones among them and is kept for compatibility; a store without a <see cref="StoreKind"/>
    /// is reached through the <see cref="StoreName"/> members (ADR-0200, decision 1).
    /// </summary>
    public IReadOnlyList<StoreName> StoreNames => ComposedSnapshot.StoreNames;

    /// <summary>How many bytes of stored contents the snapshot holds.</summary>
    public long ByteCount => ComposedSnapshot.ByteCount;

    internal SurlServer Owner { get; }

    internal ComposedSnapshot ComposedSnapshot { get; }
}
