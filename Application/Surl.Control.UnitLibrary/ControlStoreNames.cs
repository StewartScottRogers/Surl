using Surl.Protocol.Abstractions;

namespace Surl.Control;

/// <summary>
/// The names a query gives the stores (ADR-0195 decision 8, ADR-0200 decisions 1 and 4): those the target's
/// <see cref="StoreName.WellKnown"/> lists plus each additional store the target's <see cref="IControlTarget.StoreNames"/> lists, as an event's <c>store</c> member is written. A well-known store the instance does not hold is still a name, which the target refuses with a conflict (ADR-0195 decision 4).
/// </summary>
/// <param name="target">The instance's control target, asked for its store names on every use.</param>
internal sealed class ControlStoreNames(IControlTarget target)
{
    /// <summary>Every store name, in ordinal order, separated by a comma and a space, for a refusal's message.</summary>
    public string AllInOrdinalOrder =>
        string.Join(", ", KnownNames.Select(name => name.Text).Order(StringComparer.Ordinal));

    /// <summary>The store a name names.</summary>
    /// <param name="name">The name, compared ordinally.</param>
    /// <returns>The store's name, or <see langword="null"/> when the name is neither well known nor held by the instance.</returns>
    public StoreName? Find(string name) =>
        KnownNames.Cast<StoreName?>().FirstOrDefault(known => known!.Value.Text == name);

    private IEnumerable<StoreName> KnownNames => StoreName.WellKnown.Union(target.StoreNames);

    /// <summary>Reads the value of the <c>stores</c> query key: store names separated by commas.</summary>
    /// <param name="stores">The value, or <see langword="null"/> when the key is absent.</param>
    /// <returns>The stores named, each once, or <see langword="null"/> when the key is absent.</returns>
    /// <exception cref="ControlErrorException">
    /// <c>400 bad_request</c>: the value or one of its elements is empty, or an element names no store.
    /// </exception>
    public IReadOnlyCollection<StoreName>? ReadSelection(string? stores)
    {
        if (stores is null)
        {
            return null;
        }

        var named = stores.Split(',').Select(Find).ToArray();

        return named.All(name => name is not null)
            ? [.. named.Select(name => name!.Value).Distinct()]
            : throw new ControlErrorException(ControlError.BadRequest(
                $"query key stores must name one or more of {AllInOrdinalOrder}, separated by commas"));
    }
}
