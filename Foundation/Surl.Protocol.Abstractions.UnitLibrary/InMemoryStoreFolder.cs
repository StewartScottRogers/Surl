namespace Surl.Protocol.Abstractions;

/// <summary>
/// An <see cref="IStoreFolder"/> held in memory, for tests; <see cref="IsDurable"/> is always
/// <see langword="false"/>. It is safe for concurrent calls.
/// </summary>
/// <param name="description">The text <see cref="Description"/> returns.</param>
public sealed class InMemoryStoreFolder(string description = "memory") : IStoreFolder
{
    private readonly object gate = new();
    private readonly Dictionary<string, byte[]> files = new(StringComparer.Ordinal);

    /// <inheritdoc />
    public bool IsDurable => false;

    /// <inheritdoc />
    public string Description { get; } = description;

    /// <inheritdoc />
    public Task<Stream?> OpenReadAsync(string path, CancellationToken cancellationToken)
    {
        CheckPath(path);
        lock (gate)
        {
            Stream? stream = files.TryGetValue(path, out var bytes) ? new MemoryStream(bytes, writable: false) : null;
            return Task.FromResult(stream);
        }
    }

    /// <inheritdoc />
    public Task WriteReplacingAsync(string path, ReadOnlyMemory<byte> bytes, CancellationToken cancellationToken)
    {
        CheckPath(path);
        lock (gate)
        {
            files[path] = bytes.ToArray();
        }

        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public Task DeleteAsync(string path, CancellationToken cancellationToken)
    {
        CheckPath(path);
        lock (gate)
        {
            files.Remove(path);
        }

        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public Task<IReadOnlyList<string>> ListAsync(string folder, CancellationToken cancellationToken)
    {
        if (folder.Length > 0)
        {
            CheckPath(folder);
        }

        var prefix = folder.Length == 0 ? string.Empty : folder + "/";
        SortedSet<string> names = new(StringComparer.Ordinal);
        lock (gate)
        {
            foreach (var path in files.Keys.Where(key => key.StartsWith(prefix, StringComparison.Ordinal)))
            {
                var rest = path[prefix.Length..];
                var slash = rest.IndexOf('/');
                names.Add(slash < 0 ? rest : rest[..slash]);
            }
        }

        return Task.FromResult<IReadOnlyList<string>>([.. names]);
    }

    private static void CheckPath(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        foreach (var segment in path.Split('/'))
        {
            if (segment.Length == 0 || segment == "." || segment == ".." || segment.Contains('\\'))
            {
                throw new ArgumentException($"The path '{path}' must be relative, '/'-separated and stay inside the folder.", nameof(path));
            }
        }
    }
}
