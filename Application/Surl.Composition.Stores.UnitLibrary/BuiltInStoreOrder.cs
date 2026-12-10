using Surl.Protocol.Abstractions;

namespace Surl.Composition.Stores;

/// <summary>
/// The order a whole instance resets, snapshots and restores the built-in stores in, written once as data
/// (ADR-0200, decision 3 and its 2026-12-09 amendment): each built-in declares every built-in before it here as its
/// <see cref="ISurlStore.Dependencies"/>, so the derived order is this sequence whatever order they are registered in.
/// </summary>
public static class BuiltInStoreOrder
{
    private const int RequiredStoreCount = 4;

    private static readonly StoreName[] Sequence =
    [
        StoreName.Content,
        StoreName.Mail,
        StoreName.Bus,
        StoreName.Accounts,
        StoreName.ProxyAccounts,
        StoreName.TlsSrpAccounts,
        StoreName.Keyspace,
        StoreName.Directory,
        StoreName.Exchanges,
        StoreName.Producers,
        StoreName.Sessions,
        StoreName.Zones,
        StoreName.Uploads,
    ];

    /// <summary>Lists the built-in stores that come before a store in every order.</summary>
    /// <param name="store">The store's name.</param>
    /// <returns>Every built-in before <paramref name="store"/> in the sequence; none for a name that is not a built-in's.</returns>
    public static IReadOnlyList<StoreName> Before(StoreName store)
    {
        var position = Array.IndexOf(Sequence, store);
        return position < 0 ? [] : Sequence[..position];
    }

    /// <summary>
    /// Tells whether a built-in store exists only when its server is composed or served: every built-in after the four
    /// every instance holds (content, mail, bus and accounts).
    /// </summary>
    /// <param name="store">The store's name.</param>
    /// <returns><see langword="true"/> when the instance may hold no store of that name.</returns>
    internal static bool IsOptional(StoreName store) => Array.IndexOf(Sequence, store) >= RequiredStoreCount;
}
