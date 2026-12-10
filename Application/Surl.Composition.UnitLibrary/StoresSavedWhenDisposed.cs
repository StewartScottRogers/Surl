namespace Surl.Composition;

/// <summary>
/// Saves the stores when it goes out of scope, however the scope ends, and writes a <c>surl: warning:</c> line to the log
/// for each store that could not be saved (ADR-0200, Amendments 2026-12-09, BL-2519 and BL-2527). The writes ignore any
/// cancellation: the token that stopped serving is cancelled by now.
/// </summary>
/// <param name="stores">The stores to save.</param>
/// <param name="log">Where the warnings go.</param>
internal sealed class StoresSavedWhenDisposed(ComposedStores stores, TextWriter log) : IAsyncDisposable
{
    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        foreach (var failure in await stores.SaveAsync(CancellationToken.None))
        {
            log.WriteLine("surl: warning: " + failure);
        }
    }
}
