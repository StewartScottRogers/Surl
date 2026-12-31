namespace Surl.Content;

/// <summary>
/// Thrown by <see cref="ContentStore.LoadAndPersistOwnersAsync"/> when the persisted owner records
/// cannot be loaded (ADR-0241 decision 2): the file cannot be read, or it does not parse. Nothing is
/// loaded, and nothing is overwritten. The composition root answers it with
/// <c>CouldNotReadFile</c> (37) and <c>surl: (37) Could not read &lt;FilePath&gt;: &lt;Message&gt;</c>.
/// </summary>
public sealed class OwnerRecordsLoadException : Exception
{
    /// <summary>
    /// Creates the exception.
    /// </summary>
    /// <param name="filePath">The full path of the owner records file.</param>
    /// <param name="reason">Why it cannot be loaded, the exception's message.</param>
    /// <param name="innerException">The exception behind it, or <see langword="null"/>.</param>
    public OwnerRecordsLoadException(string filePath, string reason, Exception? innerException = null)
        : base(reason, innerException)
    {
        FilePath = filePath;
    }

    /// <summary>
    /// The full path of the owner records file.
    /// </summary>
    public string FilePath { get; }
}
