using Surl.Protocol.Abstractions;

namespace Surl.Control;

/// <summary>
/// The names a query gives the stores (ADR-0195 decision 8): each <see cref="StoreKind"/> in snake case, as an event's
/// <c>store</c> member is written.
/// </summary>
internal static class ControlStoreNames
{
    /// <summary>Every store name, in ordinal order, separated by a comma and a space, for a refusal's message.</summary>
    public static string AllInOrdinalOrder =>
        string.Join(", ", Enum.GetValues<StoreKind>().Select(ControlEventKinds.SnakeCase).Order(StringComparer.Ordinal));

    /// <summary>The store a name names.</summary>
    /// <param name="name">The name, compared ordinally.</param>
    /// <returns>The store, or <see langword="null"/> when no store has that name.</returns>
    public static StoreKind? Find(string name)
    {
        foreach (var kind in Enum.GetValues<StoreKind>())
        {
            if (ControlEventKinds.SnakeCase(kind) == name)
            {
                return kind;
            }
        }

        return null;
    }

    /// <summary>Reads the value of the <c>stores</c> query key: store names separated by commas.</summary>
    /// <param name="stores">The value, or <see langword="null"/> when the key is absent.</param>
    /// <returns>The stores named, each once, or <see langword="null"/> when the key is absent.</returns>
    /// <exception cref="ControlErrorException">
    /// <c>400 bad_request</c>: the value or one of its elements is empty, or an element names no store.
    /// </exception>
    public static IReadOnlyCollection<StoreKind>? ReadSelection(string? stores)
    {
        if (stores is null)
        {
            return null;
        }

        var named = stores.Split(',').Select(Find).ToArray();

        return named.All(kind => kind is not null)
            ? [.. named.Select(kind => kind!.Value).Distinct()]
            : throw new ControlErrorException(ControlError.BadRequest(
                $"query key stores must name one or more of {AllInOrdinalOrder}, separated by commas"));
    }
}
