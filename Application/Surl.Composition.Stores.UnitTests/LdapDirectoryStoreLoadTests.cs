using Surl.Authentication;
using System.Text;
using Surl.Content;
using Surl.Protocol.Abstractions;
using Surl.Protocol.Ldap;

namespace Surl.Composition.Stores;

/// <summary>
/// The LDAP directory loaded through its registration's <c>LoadAsync</c> over an <see cref="IStoreFolder"/>
/// (ADR-0200 decision 2, BL-2509): what the start loads the LDAP directory through (BL-2512).
/// </summary>
[TestClass]
public sealed class LdapDirectoryStoreLoadTests
{
    private const string Ldif = "dn: dc=example,dc=com\nobjectClass: domain\ndc: example\n\ndn: ou=staff,dc=example,dc=com\nobjectClass: organizationalUnit\nou: staff\n";

    public TestContext TestContext { get; set; } = null!;

    private static string DirectoryFolderPath => Path.Join(InMemoryContentFileSystem.RootPath, ".surl", "ldap");

    private async Task<InMemoryContentFileSystem> FileSystemHoldingAsync(string? text)
    {
        var fileSystem = new InMemoryContentFileSystem(TimeProvider.System);
        if (text is not null)
        {
            fileSystem.CreateDirectory(DirectoryFolderPath);
            await using var stream = fileSystem.CreateFileForAsyncWrite(Path.Join(DirectoryFolderPath, LdapDirectoryFile.FileName));
            await stream.WriteAsync(Encoding.UTF8.GetBytes(text), TestContext.CancellationToken);
        }

        return fileSystem;
    }

    private static StoreLoadContext ContextOver(InMemoryContentFileSystem fileSystem) =>
        new(
            ContentFileSystemStoreFolder.ForStore(fileSystem, InMemoryContentFileSystem.RootPath, "ldap", isDurable: false),
            ContentFileSystemStoreFolder.ForStateRoot(fileSystem, InMemoryContentFileSystem.RootPath, isDurable: false));

    private static AuthenticationPolicy Policy() => new(
        new AuthenticationSettings(new AccountBook([]), false, false, new HashSet<AuthenticationMethod>()), [], TimeProvider.System);

    private Task<LdapProtocolServer> LoadAsync(StoreLoadContext context) =>
        LdapDirectoryStoreRegistration.LoadAsync(context, Policy(), false, TimeProvider.System, null, TestContext.CancellationToken);

    [TestMethod]
    public async Task LoadAsync_TheDirectoryFile_YieldsItsEntries()
    {
        var fileSystem = await FileSystemHoldingAsync(Ldif);

        var server = await LoadAsync(ContextOver(fileSystem));

        StringAssert.Contains(server.ExportDirectoryLdif(), "dn: ou=staff,dc=example,dc=com");
        Assert.AreEqual(server.ExportDirectoryLdif(), LdapDirectoryStoreRegistration.ReadLdif(server).Value);
    }

    [TestMethod]
    public async Task LoadAsync_NoFile_IsAnEmptyDirectory()
    {
        var empty = new LdapProtocolServer(Policy(), Policy(), TimeProvider.System).ExportDirectoryLdif();

        var server = await LoadAsync(ContextOver(await FileSystemHoldingAsync(null)));

        Assert.AreEqual(empty, server.ExportDirectoryLdif());
    }

    [TestMethod]
    public async Task LoadAsync_AMalformedFile_ThrowsStoreLoadExceptionNamingTheFileAndReason()
    {
        var fileSystem = await FileSystemHoldingAsync("dn: o=a\no:< file:///etc/passwd\n");

        var exception = await Assert.ThrowsExactlyAsync<StoreLoadException>(() => LoadAsync(ContextOver(fileSystem)));

        Assert.AreEqual(Path.Join(DirectoryFolderPath, LdapDirectoryFile.FileName), exception.FilePath);
        Assert.AreEqual("line 2: a URL value", exception.Reason);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public async Task LoadAsync_AFileThatCannotBeRead_ThrowsStoreLoadExceptionWithTheFailure(bool isAccessDenied)
    {
        Exception failure = isAccessDenied ? new UnauthorizedAccessException("Access is denied.") : new IOException("The disk failed.");
        var context = new StoreLoadContext(new UnreadableFolder(failure), new UnreadableFolder(failure));

        var exception = await Assert.ThrowsExactlyAsync<StoreLoadException>(() => LoadAsync(context));

        Assert.AreEqual(failure.Message, exception.Reason);
        Assert.AreEqual(Path.Join("somewhere", LdapDirectoryFile.FileName), exception.FilePath);
    }

    [TestMethod]
    public async Task LoadAsync_NoContext_Throws()
    {
        await Assert.ThrowsExactlyAsync<ArgumentNullException>(() => LoadAsync(null!));
    }

    private sealed class UnreadableFolder(Exception failure) : IStoreFolder
    {
        public bool IsDurable => false;

        public string Description => "somewhere";

        public Task<Stream?> OpenReadAsync(string path, CancellationToken cancellationToken) => throw failure;

        public Task WriteReplacingAsync(string path, ReadOnlyMemory<byte> bytes, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task DeleteAsync(string path, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<IReadOnlyList<string>> ListAsync(string folder, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
    }
}
