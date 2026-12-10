namespace Surl.Protocol.Abstractions;

/// <summary>
/// The folder a store persists through, rooted at <c>&lt;data directory&gt;/.surl/&lt;name&gt;</c> (ADR-0200,
/// decision 2). Every <c>path</c> is relative and <c>/</c>-separated, with no empty, <c>.</c> or <c>..</c> segment
/// and no root; any other throws <see cref="ArgumentException"/>, so a store cannot leave its folder.
/// </summary>
public interface IStoreFolder
{
    /// <summary>Gets whether what is written here outlives the process.</summary>
    bool IsDurable { get; }

    /// <summary>Gets where the folder is, for refusal texts.</summary>
    string Description { get; }

    /// <summary>Opens a file for reading.</summary>
    /// <param name="path">The relative path.</param>
    /// <param name="cancellationToken">Cancels the open.</param>
    /// <returns>The stream, or <see langword="null"/> when the file is missing.</returns>
    Task<Stream?> OpenReadAsync(string path, CancellationToken cancellationToken);

    /// <summary>Writes a file through a temporary name and then replaces any file already there.</summary>
    /// <param name="path">The relative path.</param>
    /// <param name="bytes">The new content.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    Task WriteReplacingAsync(string path, ReadOnlyMemory<byte> bytes, CancellationToken cancellationToken);

    /// <summary>Deletes a file; a missing file is not an error.</summary>
    /// <param name="path">The relative path.</param>
    /// <param name="cancellationToken">Cancels the delete.</param>
    Task DeleteAsync(string path, CancellationToken cancellationToken);

    /// <summary>Lists the names directly inside a folder, in ordinal order.</summary>
    /// <param name="folder">The relative folder path; empty for the folder itself.</param>
    /// <param name="cancellationToken">Cancels the listing.</param>
    Task<IReadOnlyList<string>> ListAsync(string folder, CancellationToken cancellationToken);
}
