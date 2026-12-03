using System.Diagnostics.CodeAnalysis;

namespace Surl.Content;

/// <summary>
/// <see cref="IContentFileSystem"/> over the local disk, through <c>System.IO</c>: the content store's
/// file-system seam when surl serves a data directory (<see cref="InMemoryContentFileSystem"/>
/// is the other, when it serves from memory).
/// </summary>
/// <remarks>
/// Each member is a direct call into <see cref="File"/>, <see cref="Directory"/>,
/// <see cref="FileInfo"/>, <see cref="DirectoryInfo"/>, <see cref="FileSystemInfo"/> or <see cref="FileStream"/>, except
/// <see cref="ResolveFinalPath(string)"/>, which walks the path one segment at a time because
/// the seam contract asks for every symbolic link along it to be followed.
/// </remarks>
public sealed class DiskContentFileSystem : IContentFileSystem
{
    private const int FileStreamBufferSize = 4096;

    /// <inheritdoc/>
    // Excluded from coverage: it asks the disk, and the fast tests run without one by design.
    // The Integration tests in Surl.Content.UnitTests (DiskContentFileSystemTests) cover it.
    [ExcludeFromCodeCoverage(Justification = "Covered by the Integration tests in Surl.Content.UnitTests.")]
    public ContentEntryKind GetEntryKind(string path)
    {
        if (File.Exists(path))
        {
            return ContentEntryKind.File;
        }

        return Directory.Exists(path) ? ContentEntryKind.Directory : ContentEntryKind.None;
    }

    /// <inheritdoc/>
    /// <remarks>
    /// The path is made full and normalised with <see cref="Path.GetFullPath(string)"/>, then
    /// walked from its root one segment at a time. A segment that exists, or is a symbolic link
    /// whose target does not, is replaced by
    /// <see cref="FileSystemInfo.ResolveLinkTarget(bool)"/> with <c>returnFinalTarget</c> set
    /// when it is a link; the first segment that does not exist ends the walk, and it and the
    /// rest are appended unchanged.
    /// </remarks>
    // Excluded from coverage: it asks the disk, and the fast tests run without one by design.
    // The Integration tests in Surl.Content.UnitTests (DiskContentFileSystemTests) cover it.
    [ExcludeFromCodeCoverage(Justification = "Covered by the Integration tests in Surl.Content.UnitTests.")]
    public string ResolveFinalPath(string path)
    {
        string fullPath = Path.GetFullPath(path);
        string root = Path.GetPathRoot(fullPath)!;
        string[] segments = fullPath[root.Length..].Split(
            [Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar],
            StringSplitOptions.RemoveEmptyEntries);
        string resolved = root;
        for (int index = 0; index < segments.Length; index++)
        {
            var entry = new FileInfo(Path.Join(resolved, segments[index]));
            if (!entry.Exists && !Directory.Exists(entry.FullName) && entry.LinkTarget is null)
            {
                return Path.Join([resolved, .. segments[index..]]);
            }

            resolved = entry.ResolveLinkTarget(returnFinalTarget: true)?.FullName ?? entry.FullName;
        }

        return resolved;
    }

    /// <inheritdoc/>
    // Excluded from coverage: it asks the disk, and the fast tests run without one by design.
    // The Integration tests in Surl.Content.UnitTests (DiskContentFileSystemTests) cover it.
    [ExcludeFromCodeCoverage(Justification = "Covered by the Integration tests in Surl.Content.UnitTests.")]
    public long GetFileLength(string path) => new FileInfo(path).Length;

    /// <inheritdoc/>
    // Excluded from coverage: it asks the disk, and the fast tests run without one by design.
    // The Integration tests in Surl.Content.UnitTests (DiskContentFileSystemTests) cover it.
    [ExcludeFromCodeCoverage(Justification = "Covered by the Integration tests in Surl.Content.UnitTests.")]
    public DateTimeOffset GetLastWriteTimeUtc(string path) =>
        new(File.GetLastWriteTimeUtc(path), TimeSpan.Zero);

    /// <inheritdoc/>
    /// <remarks>
    /// On Windows a file with <see cref="FileAttributes.ReadOnly"/> is read-only; on Linux and
    /// macOS one whose mode lacks <see cref="UnixFileMode.UserWrite"/>. It is not an access
    /// check: group bits, access control lists, ownership and the account surl runs as change
    /// nothing (ADR-0198 decision 1).
    /// </remarks>
    // Excluded from coverage: it asks the disk, and the fast tests run without one by design.
    // The Integration tests in Surl.Content.UnitTests (DiskContentFileSystemTests) cover it.
    [ExcludeFromCodeCoverage(Justification = "Covered by the Integration tests in Surl.Content.UnitTests.")]
    public bool IsReadOnlyFile(string path)
    {
        // One look at the disk answers both questions, so a file deleted meanwhile never throws.
        var file = new FileInfo(path);
        if (!file.Exists)
        {
            return false;
        }

        return OperatingSystem.IsWindows()
            ? file.Attributes.HasFlag(FileAttributes.ReadOnly)
            : !file.UnixFileMode.HasFlag(UnixFileMode.UserWrite);
    }

    /// <inheritdoc/>
    /// <remarks>
    /// On Windows it sets or clears <see cref="FileAttributes.ReadOnly"/>. On Linux and macOS
    /// marking removes the user, group and other write bits, and unmarking adds the user write
    /// bit only (ADR-0198 decision 1).
    /// </remarks>
    /// <exception cref="FileNotFoundException">No file is at <paramref name="path"/>.</exception>
    // Excluded from coverage: it changes a file on disk, and the fast tests run without one by
    // design. The Integration tests in Surl.Content.UnitTests (DiskContentFileSystemTests) cover it.
    [ExcludeFromCodeCoverage(Justification = "Covered by the Integration tests in Surl.Content.UnitTests.")]
    public void SetFileReadOnly(string path, bool isReadOnly)
    {
        if (!File.Exists(path))
        {
            throw new FileNotFoundException("No file is at this path.", path);
        }

        if (OperatingSystem.IsWindows())
        {
            FileAttributes attributes = File.GetAttributes(path);
            File.SetAttributes(path, isReadOnly ? attributes | FileAttributes.ReadOnly : attributes & ~FileAttributes.ReadOnly);
            return;
        }

        const UnixFileMode EveryWriteBit = UnixFileMode.UserWrite | UnixFileMode.GroupWrite | UnixFileMode.OtherWrite;
        UnixFileMode mode = File.GetUnixFileMode(path);
        File.SetUnixFileMode(path, isReadOnly ? mode & ~EveryWriteBit : mode | UnixFileMode.UserWrite);
    }

    /// <inheritdoc/>
    /// <remarks>
    /// The file is shared for reading, writing and deletion, so serving it never stops its
    /// owner from changing it; the content store stops at the end of a file that shrank.
    /// </remarks>
    // Excluded from coverage: it opens a file on disk, and the fast tests run without one by
    // design. The Integration tests in Surl.Content.UnitTests (DiskContentFileSystemTests) cover it.
    [ExcludeFromCodeCoverage(Justification = "Covered by the Integration tests in Surl.Content.UnitTests.")]
    public Stream OpenFileForAsyncRead(string path) =>
        new FileStream(
            path,
            FileMode.Open,
            FileAccess.Read,
            FileShare.ReadWrite | FileShare.Delete,
            FileStreamBufferSize,
            FileOptions.Asynchronous | FileOptions.SequentialScan);

    /// <inheritdoc/>
    /// <remarks>
    /// No entry is skipped for its attributes, so a Windows hidden or system entry is
    /// enumerated as it is on Linux and macOS; an entry the process may not read is skipped.
    /// </remarks>
    // Excluded from coverage: it asks the disk, and the fast tests run without one by design.
    // The Integration tests in Surl.Content.UnitTests (DiskContentFileSystemTests) cover it.
    [ExcludeFromCodeCoverage(Justification = "Covered by the Integration tests in Surl.Content.UnitTests.")]
    public IEnumerable<string> EnumerateDirectoryEntryNames(string path) =>
        new DirectoryInfo(path)
            .EnumerateFileSystemInfos("*", new EnumerationOptions { AttributesToSkip = 0, IgnoreInaccessible = true })
            .Select(entry => entry.Name);

    /// <inheritdoc/>
    /// <remarks>
    /// The file is shared with nobody while it is written, so no reader sees half an upload
    /// through Surl's own seam.
    /// </remarks>
    // Excluded from coverage: it creates a file on disk, and the fast tests run without one by
    // design. The Integration tests in Surl.Content.UnitTests (DiskContentFileSystemTests) cover it.
    [ExcludeFromCodeCoverage(Justification = "Covered by the Integration tests in Surl.Content.UnitTests.")]
    public Stream CreateFileForAsyncWrite(string path) =>
        new FileStream(
            path,
            FileMode.Create,
            FileAccess.Write,
            FileShare.None,
            FileStreamBufferSize,
            FileOptions.Asynchronous | FileOptions.SequentialScan);

    /// <inheritdoc/>
    /// <remarks>
    /// The file is shared with nobody while it is open, so no reader sees half an upload
    /// through Surl's own seam.
    /// </remarks>
    // Excluded from coverage: it opens a file on disk, and the fast tests run without one by
    // design. The Integration tests in Surl.Content.UnitTests (DiskContentFileSystemTests) cover it.
    [ExcludeFromCodeCoverage(Justification = "Covered by the Integration tests in Surl.Content.UnitTests.")]
    public Stream OpenFileForAsyncReadWrite(string path) =>
        new FileStream(
            path,
            FileMode.OpenOrCreate,
            FileAccess.ReadWrite,
            FileShare.None,
            FileStreamBufferSize,
            FileOptions.Asynchronous | FileOptions.RandomAccess);

    /// <inheritdoc/>
    // Excluded from coverage: it deletes a file on disk, and the fast tests run without one by
    // design. The Integration tests in Surl.Content.UnitTests (DiskContentFileSystemTests) cover it.
    [ExcludeFromCodeCoverage(Justification = "Covered by the Integration tests in Surl.Content.UnitTests.")]
    public void DeleteFile(string path) => File.Delete(path);

    /// <inheritdoc/>
    // Excluded from coverage: it renames a file on disk, and the fast tests run without one by
    // design. The Integration tests in Surl.Content.UnitTests (DiskContentFileSystemTests) cover it.
    [ExcludeFromCodeCoverage(Justification = "Covered by the Integration tests in Surl.Content.UnitTests.")]
    public void MoveFileReplacing(string source, string destination) =>
        File.Move(source, destination, overwrite: true);

    /// <inheritdoc/>
    /// <remarks>An entry at the destination is kept, and <see cref="IOException"/> thrown.</remarks>
    // Excluded from coverage: it renames a file on disk, and the fast tests run without one by
    // design. The Integration tests in Surl.Content.UnitTests (DiskContentFileSystemTests) cover it.
    [ExcludeFromCodeCoverage(Justification = "Covered by the Integration tests in Surl.Content.UnitTests.")]
    public void MoveFileWithoutReplacing(string source, string destination) =>
        File.Move(source, destination, overwrite: false);

    /// <inheritdoc/>
    /// <remarks>
    /// A directory is set through <see cref="Directory.SetLastWriteTimeUtc(string, DateTime)"/>,
    /// because Windows opens a directory only with the flag that member passes.
    /// </remarks>
    // Excluded from coverage: it changes an entry on disk, and the fast tests run without one by
    // design. The Integration tests in Surl.Content.UnitTests (DiskContentFileSystemTests) cover it.
    [ExcludeFromCodeCoverage(Justification = "Covered by the Integration tests in Surl.Content.UnitTests.")]
    public void SetLastWriteTimeUtc(string path, DateTimeOffset lastWriteTimeUtc)
    {
        if (Directory.Exists(path))
        {
            Directory.SetLastWriteTimeUtc(path, lastWriteTimeUtc.UtcDateTime);
        }
        else
        {
            File.SetLastWriteTimeUtc(path, lastWriteTimeUtc.UtcDateTime);
        }
    }

    /// <inheritdoc/>
    // Excluded from coverage: it creates directories on disk, and the fast tests run without one
    // by design. The Integration tests in Surl.Content.UnitTests (DiskContentFileSystemTests) cover it.
    [ExcludeFromCodeCoverage(Justification = "Covered by the Integration tests in Surl.Content.UnitTests.")]
    public void CreateDirectory(string path) => Directory.CreateDirectory(path);

    /// <inheritdoc/>
    // Excluded from coverage: it renames a directory on disk, and the fast tests run without one
    // by design. The Integration tests in Surl.Content.UnitTests (DiskContentFileSystemTests) cover it.
    [ExcludeFromCodeCoverage(Justification = "Covered by the Integration tests in Surl.Content.UnitTests.")]
    public void MoveDirectory(string source, string destination) => Directory.Move(source, destination);

    /// <inheritdoc/>
    /// <remarks>A directory that is not empty is kept, and <see cref="IOException"/> thrown.</remarks>
    // Excluded from coverage: it removes a directory on disk, and the fast tests run without one
    // by design. The Integration tests in Surl.Content.UnitTests (DiskContentFileSystemTests) cover it.
    [ExcludeFromCodeCoverage(Justification = "Covered by the Integration tests in Surl.Content.UnitTests.")]
    public void RemoveEmptyDirectory(string path) => Directory.Delete(path, recursive: false);
}
