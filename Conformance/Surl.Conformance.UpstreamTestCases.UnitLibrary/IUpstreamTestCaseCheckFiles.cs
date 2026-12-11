namespace Surl.Conformance.UpstreamTestCases;

/// <summary>
/// The file-system operations a recognised <c>&lt;precheck&gt;</c> or <c>&lt;postcheck&gt;</c> line
/// performs (ADR-0080, amendment of BL-2340), behind a seam so the actions are tested without a
/// disk. Every path is a full path.
/// </summary>
public interface IUpstreamTestCaseCheckFiles
{
    /// <summary>Reports whether <paramref name="path"/> is a file.</summary>
    /// <param name="path">The path.</param>
    /// <returns><see langword="true"/> when a file exists there.</returns>
    bool FileExists(string path);

    /// <summary>Reports whether <paramref name="path"/> is a directory.</summary>
    /// <param name="path">The path.</param>
    /// <returns><see langword="true"/> when a directory exists there.</returns>
    bool DirectoryExists(string path);

    /// <summary>Reads a file's bytes.</summary>
    /// <param name="path">The file.</param>
    /// <returns>The bytes.</returns>
    byte[] ReadAllBytes(string path);

    /// <summary>Creates or replaces a file with <paramref name="bytes"/>.</summary>
    /// <param name="path">The file.</param>
    /// <param name="bytes">Its content.</param>
    void WriteAllBytes(string path, byte[] bytes);

    /// <summary>Creates a directory whose parent exists.</summary>
    /// <param name="path">The directory.</param>
    void CreateDirectory(string path);

    /// <summary>Deletes an empty directory.</summary>
    /// <param name="path">The directory.</param>
    /// <exception cref="IOException">The directory is missing or not empty.</exception>
    void DeleteEmptyDirectory(string path);

    /// <summary>Deletes a file; a missing file is not an error.</summary>
    /// <param name="path">The file.</param>
    void DeleteFile(string path);

    /// <summary>Moves a file, replacing a file at the destination.</summary>
    /// <param name="source">The file to move.</param>
    /// <param name="destination">Where it goes.</param>
    void MoveFile(string source, string destination);

    /// <summary>Gets a file's last-write time.</summary>
    /// <param name="path">The file.</param>
    /// <returns>The time.</returns>
    DateTimeOffset GetLastWriteTime(string path);

    /// <summary>Sets a file's last-write time.</summary>
    /// <param name="path">The file.</param>
    /// <param name="time">The time.</param>
    void SetLastWriteTime(string path, DateTimeOffset time);

    /// <summary>Marks a file read-only.</summary>
    /// <param name="path">The file.</param>
    void MakeReadOnly(string path);

    /// <summary>Makes a file marked by <see cref="MakeReadOnly"/> writable again.</summary>
    /// <param name="path">The file.</param>
    void MakeWritable(string path);
}
