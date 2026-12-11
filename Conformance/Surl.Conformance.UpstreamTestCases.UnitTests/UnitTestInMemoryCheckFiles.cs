namespace Surl.Conformance.UpstreamTestCases;

/// <summary>
/// The check actions' files and directories held in memory by full path, a read-only file
/// refusing to be deleted as Windows refuses it.
/// </summary>
internal sealed class UnitTestInMemoryCheckFiles : IUpstreamTestCaseCheckFiles
{
    public Dictionary<string, byte[]> Files { get; } = new(StringComparer.Ordinal);

    public Dictionary<string, DateTimeOffset> Times { get; } = new(StringComparer.Ordinal);

    public HashSet<string> Directories { get; } = new(StringComparer.Ordinal);

    public HashSet<string> ReadOnly { get; } = new(StringComparer.Ordinal);

    public bool FileExists(string path) => Files.ContainsKey(path);

    public bool DirectoryExists(string path) => Directories.Contains(path);

    public byte[] ReadAllBytes(string path) => Files[path];

    public void WriteAllBytes(string path, byte[] bytes) => Files[path] = bytes;

    public void CreateDirectory(string path) => Directories.Add(path);

    public void DeleteEmptyDirectory(string path)
    {
        if (!Directories.Contains(path)
            || Files.Keys.Concat(Directories).Any(entry => Path.GetDirectoryName(entry) == path))
        {
            throw new IOException($"{path} is missing or not empty");
        }

        Directories.Remove(path);
    }

    public void DeleteFile(string path)
    {
        if (ReadOnly.Contains(path))
        {
            throw new UnauthorizedAccessException($"{path} is read-only");
        }

        Files.Remove(path);
    }

    public void MoveFile(string source, string destination)
    {
        Files[destination] = Files[source];
        Files.Remove(source);
    }

    public DateTimeOffset GetLastWriteTime(string path) => Times[path];

    public void SetLastWriteTime(string path, DateTimeOffset time) => Times[path] = time;

    public void MakeReadOnly(string path) => ReadOnly.Add(path);

    public void MakeWritable(string path)
    {
        if (!Files.ContainsKey(path))
        {
            throw new FileNotFoundException($"{path} is missing");
        }

        ReadOnly.Remove(path);
    }
}
