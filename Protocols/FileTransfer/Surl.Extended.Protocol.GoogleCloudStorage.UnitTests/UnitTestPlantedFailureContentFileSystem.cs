using Surl.Content;
using Surl.PeerDisclosure;

namespace Surl.Extended.Protocol.GoogleCloudStorage;

/// <summary>
/// An in-memory content file system whose reads, writes and listings fail with an <see cref="IOException"/>
/// that carries every <see cref="PlantedPeerSecrets"/> value (as a Windows path, a POSIX path, a user name,
/// a message and a version string, with an inner exception of the same), as a disk that broke would.
/// The entry kind, final path and last write time pass through, so a request still finds its object
/// before the read fails; with <c>failsEverywhere</c> they fail too.
/// </summary>
/// <param name="inner">The file system the passing calls go to.</param>
/// <param name="failsEverywhere">True to fail the lookups as well.</param>
internal sealed class UnitTestPlantedFailureContentFileSystem(InMemoryContentFileSystem inner, bool failsEverywhere = false) : IContentFileSystem
{
    public static IOException Failure() => new(
        $"{PlantedPeerSecrets.ExceptionMessage} at {PlantedPeerSecrets.WindowsPath} and {PlantedPeerSecrets.PosixPath} for {PlantedPeerSecrets.UserName} on {PlantedPeerSecrets.VersionString}",
        new IOException(PlantedPeerSecrets.ExceptionMessage + " " + PlantedPeerSecrets.WindowsPath));

    private T Lookup<T>(Func<T> pass) => failsEverywhere ? throw Failure() : pass();

    public ContentEntryKind GetEntryKind(string path) => Lookup(() => inner.GetEntryKind(path));

    public string ResolveFinalPath(string path) => Lookup(() => inner.ResolveFinalPath(path));

    public long GetFileLength(string path) => throw Failure();

    public DateTimeOffset GetLastWriteTimeUtc(string path) => Lookup(() => inner.GetLastWriteTimeUtc(path));

    public Stream OpenFileForAsyncRead(string path) => throw Failure();

    public IEnumerable<string> EnumerateDirectoryEntryNames(string path) => throw Failure();

    public Stream CreateFileForAsyncWrite(string path) => throw Failure();

    public Stream OpenFileForAsyncReadWrite(string path) => throw Failure();

    public void DeleteFile(string path) => throw Failure();

    public void MoveFileReplacing(string source, string destination) => throw Failure();

    public void MoveFileWithoutReplacing(string source, string destination) => throw Failure();

    public void SetLastWriteTimeUtc(string path, DateTimeOffset lastWriteTimeUtc) => throw Failure();

    public void MoveDirectory(string source, string destination) => throw Failure();

    public void CreateDirectory(string path) => throw Failure();

    public void RemoveEmptyDirectory(string path) => throw Failure();
}
