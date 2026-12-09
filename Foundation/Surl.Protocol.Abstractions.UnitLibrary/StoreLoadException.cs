namespace Surl.Protocol.Abstractions;

/// <summary>Thrown by <see cref="ISurlStore.LoadAsync"/> when a persisted file is malformed.</summary>
/// <param name="filePath">The file that could not be read.</param>
/// <param name="reason">The store's own text for why.</param>
public sealed class StoreLoadException(string filePath, string reason)
    : Exception($"Could not read {filePath}: {reason}")
{
    /// <summary>Gets the file that could not be read.</summary>
    public string FilePath { get; } = filePath;

    /// <summary>Gets why it could not be read.</summary>
    public string Reason { get; } = reason;
}
