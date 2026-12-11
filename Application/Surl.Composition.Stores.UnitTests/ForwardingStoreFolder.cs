using Surl.Protocol.Abstractions;

namespace Surl.Composition.Stores;

/// <summary>
/// A folder that forwards every call to another, so a test can give a store a folder that is not the content file
/// system's own and make it take the route it takes for any <see cref="IStoreFolder"/> a host supplies.
/// </summary>
/// <param name="inner">The folder every call is forwarded to.</param>
internal sealed class ForwardingStoreFolder(IStoreFolder inner) : IStoreFolder
{
    /// <inheritdoc />
    public bool IsDurable => inner.IsDurable;

    /// <inheritdoc />
    public string Description => inner.Description;

    /// <inheritdoc />
    public Task<Stream?> OpenReadAsync(string path, CancellationToken cancellationToken) => inner.OpenReadAsync(path, cancellationToken);

    /// <inheritdoc />
    public Task WriteReplacingAsync(string path, ReadOnlyMemory<byte> bytes, CancellationToken cancellationToken) =>
        inner.WriteReplacingAsync(path, bytes, cancellationToken);

    /// <inheritdoc />
    public Task DeleteAsync(string path, CancellationToken cancellationToken) => inner.DeleteAsync(path, cancellationToken);

    /// <inheritdoc />
    public Task<IReadOnlyList<string>> ListAsync(string folder, CancellationToken cancellationToken) => inner.ListAsync(folder, cancellationToken);
}
