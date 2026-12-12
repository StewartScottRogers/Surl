namespace Surl.Composition.Stores;

/// <summary>
/// A bounded, oldest-first list the <c>otlp</c> store keeps one kind of item in: past the bound the oldest are dropped and counted
/// (ADR-0212 decision 5). It is not thread-safe; the store's lock guards it.
/// </summary>
/// <typeparam name="T">The item type.</typeparam>
internal sealed class OtlpBook<T>
{
    private List<T> items = [];

    /// <summary>The items held, oldest first.</summary>
    public IReadOnlyList<T> Items => items;

    /// <summary>How many items the bound has dropped since the last clear.</summary>
    public long Dropped { get; private set; }

    /// <summary>Appends items, then drops the oldest past <paramref name="capacity"/>.</summary>
    /// <param name="added">The items, in order.</param>
    /// <param name="capacity">The most items to hold.</param>
    public void Add(IEnumerable<T> added, int capacity)
    {
        items.AddRange(added);
        var excess = items.Count - capacity;
        if (excess > 0)
        {
            items.RemoveRange(0, excess);
            Dropped += excess;
        }
    }

    /// <summary>Empties the book and its drop count.</summary>
    public void Clear()
    {
        items = [];
        Dropped = 0;
    }

    /// <summary>Copies what the book holds.</summary>
    /// <returns>The items and the drop count.</returns>
    public (T[] Items, long Dropped) Copy() => ([.. items], Dropped);

    /// <summary>Replaces what the book holds with a copy.</summary>
    /// <param name="copy">What <see cref="Copy"/> returned.</param>
    public void Restore((T[] Items, long Dropped) copy)
    {
        items = [.. copy.Items];
        Dropped = copy.Dropped;
    }
}
