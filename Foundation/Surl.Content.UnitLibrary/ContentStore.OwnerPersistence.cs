namespace Surl.Content;

/// <content>
/// Keeping the owner records in <c>&lt;served root&gt;/.surl/owners</c> (ADR-0241 decision 2), which a
/// host turns on for a data directory. The file is under <c>.surl</c>, so it is never served.
/// </content>
public sealed partial class ContentStore
{
    /// <summary>
    /// The reason an owner records file that does not parse is refused with:
    /// <c>not an owner record file</c>.
    /// </summary>
    public const string MalformedOwnerRecordsReason = "not an owner record file";

    private const string OwnerRecordsFileName = "owners";

    private const string TemporaryOwnerRecordsPrefix = ".owners-";

    // Both are read and written only under ownersGate.
    private string? ownerRecordsPath;
    private string? ownerRecordsWriteFailure;

    /// <summary>
    /// The full path of the file the owner records are kept in; <see langword="null"/> while they are
    /// held in memory only.
    /// </summary>
    public string? OwnerRecordsPath
    {
        get
        {
            lock (ownersGate)
            {
                return ownerRecordsPath;
            }
        }
    }

    /// <summary>
    /// Loads <c>&lt;served root&gt;/.surl/owners</c>, when there is one, in place of the records held,
    /// and from then on rewrites it after every change of a record, through
    /// <c>.owners-&lt;guid&gt;</c> beside it and <see cref="IContentFileSystem.MoveFileReplacing"/>.
    /// A host calls it once, before it serves, for a data directory only. Its bytes are
    /// <see cref="OwnerRecordsFormat"/>'s.
    /// </summary>
    /// <remarks>
    /// A rewrite that fails never fails the change that caused it: the change stays in memory, the next
    /// change writes the whole file again, and <see cref="SaveUnsavedOwners"/> reports a file still behind.
    /// </remarks>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <exception cref="OwnerRecordsLoadException">The file cannot be read (its message is
    /// <c>The owner records could not be read.</c>) or does not parse (its message is
    /// <see cref="MalformedOwnerRecordsReason"/>).</exception>
    public async Task LoadAndPersistOwnersAsync(CancellationToken cancellationToken)
    {
        string path = Path.Join(ServedRoot, ServiceStateFolderName, OwnerRecordsFileName);
        Dictionary<string, Ownership> loaded = await ReadOwnerRecordsAsync(path, cancellationToken);
        lock (ownersGate)
        {
            ReplaceOwners(loaded);
            ownerRecordsPath = path;
        }
    }

    /// <summary>
    /// Writes the owner records file again when its last rewrite failed, so a host can say so as it
    /// stops. Does nothing when the file is up to date or the records are held in memory only.
    /// </summary>
    /// <exception cref="IOException">The file still cannot be written.</exception>
    public void SaveUnsavedOwners()
    {
        lock (ownersGate)
        {
            if (ownerRecordsWriteFailure is null)
            {
                return;
            }

            WriteOwnerRecords();
            if (ownerRecordsWriteFailure is not null)
            {
                throw new IOException($"The owner records file {ownerRecordsPath} could not be written: {ownerRecordsWriteFailure}");
            }
        }
    }

    private async Task<Dictionary<string, Ownership>> ReadOwnerRecordsAsync(string path, CancellationToken cancellationToken)
    {
        IContentFileSystem fileSystem = rootContainer.FileSystem;
        try
        {
            if (fileSystem.GetEntryKind(path) != ContentEntryKind.File)
            {
                return new Dictionary<string, Ownership>(StringComparer.Ordinal);
            }

            using Stream file = fileSystem.OpenFileForAsyncRead(path);
            using var bytes = new MemoryStream();
            await file.CopyToAsync(bytes, cancellationToken);
            return OwnerRecordsFormat.Decode(bytes.ToArray());
        }
        catch (InvalidDataException exception)
        {
            throw new OwnerRecordsLoadException(path, MalformedOwnerRecordsReason, exception);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            throw new OwnerRecordsLoadException(path, "The owner records could not be read.", exception);
        }
    }

    // Called under ownersGate after a record changed, so the file always ends as the latest change left
    // the records.
    private void WriteOwnerRecords()
    {
        if (ownerRecordsPath is null)
        {
            return;
        }

        IContentFileSystem fileSystem = rootContainer.FileSystem;
        string stateFolder = Path.Join(ServedRoot, ServiceStateFolderName);
        string temporaryPath = Path.Join(stateFolder, TemporaryOwnerRecordsPrefix + Guid.NewGuid().ToString("N"));
        try
        {
            fileSystem.CreateDirectory(stateFolder);
            using (Stream file = fileSystem.CreateFileForAsyncWrite(temporaryPath))
            {
                file.Write(OwnerRecordsFormat.Encode(ownersByKey));
            }

            fileSystem.MoveFileReplacing(temporaryPath, ownerRecordsPath);
            ownerRecordsWriteFailure = null;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            ownerRecordsWriteFailure = exception.Message;
            DeleteTemporaryOwnerRecords(temporaryPath);
        }
    }

    private void DeleteTemporaryOwnerRecords(string temporaryPath)
    {
        try
        {
            rootContainer.FileSystem.DeleteFile(temporaryPath);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // Left behind: nothing under .surl is served, and the load reads only the owners file.
        }
    }
}
