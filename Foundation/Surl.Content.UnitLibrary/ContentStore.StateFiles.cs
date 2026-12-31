namespace Surl.Content;

/// <content>
/// Reading and rewriting one of the store's own record files under <c>&lt;served root&gt;/.surl</c>.
/// </content>
public sealed partial class ContentStore
{
    private string StateFilePath(string fileName) => Path.Join(ServedRoot, ServiceStateFolderName, fileName);

    // The file's bytes; null when there is no file.
    private async Task<byte[]?> ReadStateFileAsync(string path, CancellationToken cancellationToken)
    {
        IContentFileSystem fileSystem = rootContainer.FileSystem;
        if (fileSystem.GetEntryKind(path) != ContentEntryKind.File)
        {
            return null;
        }

        using Stream file = fileSystem.OpenFileForAsyncRead(path);
        using var bytes = new MemoryStream();
        await file.CopyToAsync(bytes, cancellationToken);
        return bytes.ToArray();
    }

    // Writes the file whole through a temporary one beside it; what failed, or null.
    private Exception? TryRewriteStateFile(string path, string temporaryPrefix, byte[] bytes)
    {
        IContentFileSystem fileSystem = rootContainer.FileSystem;
        string stateFolder = Path.Join(ServedRoot, ServiceStateFolderName);
        string temporaryPath = Path.Join(stateFolder, temporaryPrefix + Guid.NewGuid().ToString("N"));
        try
        {
            fileSystem.CreateDirectory(stateFolder);
            using (Stream file = fileSystem.CreateFileForAsyncWrite(temporaryPath))
            {
                file.Write(bytes);
            }

            fileSystem.MoveFileReplacing(temporaryPath, path);
            return null;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            DeleteTemporaryStateFile(temporaryPath);
            return exception;
        }
    }

    private void DeleteTemporaryStateFile(string temporaryPath)
    {
        try
        {
            rootContainer.FileSystem.DeleteFile(temporaryPath);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // Left behind: nothing under .surl is served, and a load reads only the record file itself.
        }
    }
}
