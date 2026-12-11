namespace Surl.Composition.Stores;

/// <summary>
/// Saves the stores when it goes out of scope, however the scope ends, and keeps the message of each store that could not
/// be saved in <see cref="Failures"/> (ADR-0200, Amendments 2026-12-09, BL-2519 and BL-2527, and 2026-12-10, BL-2529).
/// The writes ignore any cancellation: the token that stopped serving is cancelled by now.
/// </summary>
/// <param name="stores">The stores to save.</param>
public sealed class StoresSavedWhenDisposed(ComposedStores stores) : IAsyncDisposable
{
    /// <summary>
    /// One <c>(23) Could not write &lt;store folder&gt;: &lt;reason&gt;</c> line for each store that could not be saved;
    /// empty until disposed, and after it when every store was saved.
    /// </summary>
    public IReadOnlyList<string> Failures { get; private set; } = [];

    /// <inheritdoc />
    public async ValueTask DisposeAsync() => Failures = await stores.SaveAsync(CancellationToken.None);
}
