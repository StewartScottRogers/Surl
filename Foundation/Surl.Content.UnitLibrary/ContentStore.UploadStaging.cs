namespace Surl.Content;

// How an upload is staged in a temporary file and renamed over its target, and where a refusal
// of the file system, or a read-only target, ends it (ADR-0198 decision 2).
public sealed partial class ContentStore
{
    /// <summary>
    /// Whether a file the store would serve is at a mapped location and the file system reports
    /// it read-only (ADR-0198 decision 2): the question a protocol asks before it answers a
    /// write. A read-only file is not replaced, appended to, resized or deleted by a peer.
    /// </summary>
    /// <remarks>
    /// Says nothing about <see cref="ContentExposureOptions.AllowUploads"/> or share access.
    /// </remarks>
    /// <param name="mapping">A mapping this content store returned, mapped or a refusal.</param>
    /// <returns><see langword="true"/> for a read-only file; <see langword="false"/> for a
    /// writable file, a directory, nothing, a hidden or <c>/.surl</c> path, a file asked for
    /// with a trailing <c>/</c>, and a refused mapping.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="mapping"/> is null.</exception>
    public bool IsReadOnlyFile(ContentPathMapping mapping)
    {
        ArgumentNullException.ThrowIfNull(mapping);
        return mapping.IsMapped
            && CurrentEntryKind(mapping, mapping.Location!) == ContentEntryKind.File
            && FileSystemOf(mapping).IsReadOnlyFile(mapping.Location!);
    }

    // Renames a staged upload over its target, asking once more whether the target may be
    // replaced: it may have been made read-only while the bytes arrived. Anything but Written
    // leaves the temporary file for the caller to delete.
    internal static ContentUploadResult RenameOverWritableTarget(IContentFileSystem fileSystem, string temporaryLocation, string location)
    {
        return fileSystem.IsReadOnlyFile(location)
            ? ContentUploadResult.NotPermitted
            : MoveStagedUpload(fileSystem, temporaryLocation, location);
    }

    // The test is not held to the mark (ADR-0198 decision 6): a seed clears it just before the
    // rename, and puts it back when the rename does not happen, so a refused seed leaves the file
    // as it was.
    private static ContentUploadResult RenameOverTargetOfTheTest(IContentFileSystem fileSystem, string temporaryLocation, string location)
    {
        if (!fileSystem.IsReadOnlyFile(location))
        {
            return MoveStagedUpload(fileSystem, temporaryLocation, location);
        }

        fileSystem.SetFileReadOnly(location, false);
        ContentUploadResult result = ContentUploadResult.NotPermitted;
        try
        {
            result = MoveStagedUpload(fileSystem, temporaryLocation, location);
            return result;
        }
        finally
        {
            if (result != ContentUploadResult.Written)
            {
                fileSystem.SetFileReadOnly(location, true);
            }
        }
    }

    private static ContentUploadResult MoveStagedUpload(IContentFileSystem fileSystem, string temporaryLocation, string location)
    {
        try
        {
            fileSystem.MoveFileReplacing(temporaryLocation, location);
            return ContentUploadResult.Written;
        }
        catch (UnauthorizedAccessException)
        {
            return ContentUploadResult.NotPermitted;
        }
    }

    // The temporary file, opened by openTemporaryFile and holding the target's bytes when the
    // upload starts from them. Null when the file system refused either step; any failure
    // deletes the temporary file.
    private static async Task<StagedUpload?> StageUploadAsync(
        IContentFileSystem fileSystem,
        string temporaryLocation,
        Func<string, Stream> openTemporaryFile,
        string? copiedLocation,
        CancellationToken cancellationToken)
    {
        Stream? temporaryFile = null;
        try
        {
            temporaryFile = openTemporaryFile(temporaryLocation);
            long copiedLength = copiedLocation is null
                ? 0
                : await CopyExistingFileAsync(fileSystem, copiedLocation, temporaryFile, cancellationToken);
            return new StagedUpload(temporaryFile, copiedLength);
        }
        catch (UnauthorizedAccessException)
        {
            DiscardStagedUpload(fileSystem, temporaryLocation, temporaryFile);
            return null;
        }
        catch (Exception)
        {
            DiscardStagedUpload(fileSystem, temporaryLocation, temporaryFile);
            throw;
        }
    }

    // A temporary file that never opened was never created, so there is nothing to delete.
    // Synchronous, for catch blocks: an await there makes the compiler rethrow through a branch
    // no exception can take, which coverage counts as missed.
    private static void DiscardStagedUpload(IContentFileSystem fileSystem, string temporaryLocation, Stream? temporaryFile)
    {
        if (temporaryFile is null)
        {
            return;
        }

        try
        {
            temporaryFile.Dispose();
        }
        finally
        {
            fileSystem.DeleteFile(temporaryLocation);
        }
    }

    // Whether the upload was written, not permitted or too large, and the written file's length.
    // An exception the caller's source throws is never taken for a refusal of the file system.
    private async Task<(ContentUploadResult Result, long Length)> WriteThroughTemporaryFileAsync(
        IContentFileSystem fileSystem,
        string location,
        Stream source,
        bool appending,
        Func<IContentFileSystem, string, string, ContentUploadResult> renameOverTarget,
        CancellationToken cancellationToken)
    {
        string temporaryLocation = TemporaryUploadLocationBeside(location);
        string? copiedLocation = appending && fileSystem.GetEntryKind(location) == ContentEntryKind.File ? location : null;
        StagedUpload? staged = await StageUploadAsync(fileSystem, temporaryLocation, fileSystem.CreateFileForAsyncWrite, copiedLocation, cancellationToken);
        if (staged is null)
        {
            return (ContentUploadResult.NotPermitted, 0);
        }

        try
        {
            long? writtenLength = await FillStagedUploadAsync(staged.Value, source, cancellationToken);
            ContentUploadResult result = writtenLength is null
                ? ContentUploadResult.TooLarge
                : renameOverTarget(fileSystem, temporaryLocation, location);
            if (result != ContentUploadResult.Written)
            {
                fileSystem.DeleteFile(temporaryLocation);
            }

            return (result, writtenLength.GetValueOrDefault());
        }
        catch (Exception)
        {
            fileSystem.DeleteFile(temporaryLocation);
            throw;
        }
    }

    // The whole file's length, or null when the upload was too large; the temporary file is
    // closed either way.
    private async Task<long?> FillStagedUploadAsync(StagedUpload staged, Stream source, CancellationToken cancellationToken)
    {
        await using Stream destination = staged.TemporaryFile;
        return await CopyWithinUploadLimitAsync(source, destination, staged.CopiedLength, cancellationToken);
    }

    private readonly record struct StagedUpload(Stream TemporaryFile, long CopiedLength);
}
