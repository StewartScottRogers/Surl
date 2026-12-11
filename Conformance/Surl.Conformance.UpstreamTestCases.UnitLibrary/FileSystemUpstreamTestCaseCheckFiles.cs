using System.Diagnostics.CodeAnalysis;

namespace Surl.Conformance.UpstreamTestCases;

/// <summary>
/// Performs a check line's file-system operations on the disk.
/// </summary>
[ExcludeFromCodeCoverage(Justification = "Reads and writes the disk; covered by FileSystemUpstreamTestCaseCheckFilesTests (Integration).")]
public sealed class FileSystemUpstreamTestCaseCheckFiles : IUpstreamTestCaseCheckFiles
{
    /// <inheritdoc/>
    public bool FileExists(string path) => File.Exists(path);

    /// <inheritdoc/>
    public bool DirectoryExists(string path) => Directory.Exists(path);

    /// <inheritdoc/>
    public byte[] ReadAllBytes(string path) => File.ReadAllBytes(path);

    /// <inheritdoc/>
    public void WriteAllBytes(string path, byte[] bytes) => File.WriteAllBytes(path, bytes);

    /// <inheritdoc/>
    public void CreateDirectory(string path) => Directory.CreateDirectory(path);

    /// <inheritdoc/>
    public void DeleteEmptyDirectory(string path) => Directory.Delete(path, recursive: false);

    /// <inheritdoc/>
    public void DeleteFile(string path) => File.Delete(path);

    /// <inheritdoc/>
    public void MoveFile(string source, string destination) => File.Move(source, destination, overwrite: true);

    /// <inheritdoc/>
    public DateTimeOffset GetLastWriteTime(string path) => new(File.GetLastWriteTimeUtc(path), TimeSpan.Zero);

    /// <inheritdoc/>
    public void SetLastWriteTime(string path, DateTimeOffset time) => File.SetLastWriteTimeUtc(path, time.UtcDateTime);

    /// <inheritdoc/>
    /// <remarks>The read-only attribute on Windows, mode <c>0444</c> elsewhere.</remarks>
    public void MakeReadOnly(string path)
    {
        if (OperatingSystem.IsWindows())
        {
            File.SetAttributes(path, FileAttributes.ReadOnly);
        }
        else
        {
            File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.GroupRead | UnixFileMode.OtherRead);
        }
    }

    /// <inheritdoc/>
    /// <remarks>The normal attributes on Windows, mode <c>0666</c> elsewhere.</remarks>
    public void MakeWritable(string path)
    {
        if (OperatingSystem.IsWindows())
        {
            File.SetAttributes(path, FileAttributes.Normal);
        }
        else
        {
            File.SetUnixFileMode(
                path,
                UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.GroupRead
                    | UnixFileMode.GroupWrite | UnixFileMode.OtherRead | UnixFileMode.OtherWrite);
        }
    }
}
