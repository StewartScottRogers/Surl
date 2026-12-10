namespace Surl.Composition;

/// <summary>
/// Disposes a <see cref="ComposedServing"/> when it goes out of scope unless <see cref="Keep"/> was called, so a start
/// that ends early for any reason releases the data-directory lock, certificates and keys the serving holds.
/// </summary>
/// <param name="serving">The serving to release.</param>
internal sealed class ServingReleasedUnlessKept(ComposedServing serving) : IAsyncDisposable
{
    private bool isKept;

    /// <summary>Stops the serving from being disposed with this guard; its owner now releases it.</summary>
    public void Keep() => isKept = true;

    /// <inheritdoc />
    public ValueTask DisposeAsync() => isKept ? ValueTask.CompletedTask : serving.DisposeAsync();
}
