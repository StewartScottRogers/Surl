using Surl.Content;
using Surl.PeerDisclosure;
using Surl.Protocol.Abstractions;
using static Surl.Protocol.Gopher.GopherTestExchange;

namespace Surl.Protocol.Gopher;

/// <summary>
/// NFR-019, ADR-0207 layer 2: the planted path, user name, exception message and version string reach no
/// byte the Gopher server sends a peer (gopher and gophers are answered alike), on a missing or refused
/// selector, a file or directory that fails to read, and a selector over the limit. Gopher has no login and
/// no refusal writer, so it has neither to check. The served root carries the planted user name.
/// </summary>
[TestClass]
public sealed class PeerDisclosureTests
{
    private static readonly string PlantedRoot = Path.Join(Path.GetTempPath(), PlantedPeerSecrets.UserName, "planted-secret-folder");

    private static readonly string PlantedFailureText =
        $"{PlantedPeerSecrets.ExceptionMessage} {PlantedPeerSecrets.WindowsPath} {PlantedPeerSecrets.PosixPath} {PlantedPeerSecrets.UserName} {PlantedPeerSecrets.VersionString}";

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    [DataRow("/absent\r\n")]
    [DataRow("/../outside\r\n")]
    [DataRow("/sub/nothing\r\n")]
    public async Task MissingOrRefusedSelector_HoldsNoPlantedValue(string request)
    {
        var sent = await SentAsync(request, FileSystem());

        AssertNothingPlanted(sent);
    }

    [TestMethod]
    [DataRow("/file.txt\r\n", typeof(IOException))]
    [DataRow("/file.txt\r\n", typeof(UnauthorizedAccessException))]
    [DataRow("/sub\r\n", typeof(IOException))]
    [DataRow("/\r\n", typeof(UnauthorizedAccessException))]
    public async Task FileSystemFault_HoldsNoPlantedValue(string request, Type failureType)
    {
        var failure = (Exception)Activator.CreateInstance(failureType, PlantedFailureText)!;

        var sent = await SentAsync(request, new UnitTestThrowingContentFileSystem(FileSystem(), failure));

        AssertNothingPlanted(sent);
    }

    [TestMethod]
    public async Task SelectorOverTheLimit_HoldsNoPlantedValue()
    {
        var sent = await SentAsync("/" + new string('x', 9000) + "\r\n", FileSystem());

        AssertNothingPlanted(sent);
    }

    [TestMethod]
    public async Task ServedFile_HoldsNoPlantedValue()
    {
        var sent = await SentAsync("/file.txt\r\n", FileSystem());

        Assert.AreEqual(FileBody, Utf8(sent));
        AssertNothingPlanted(sent);
    }

    [TestMethod]
    public async Task ServedMenu_HoldsNoPlantedValue()
    {
        var sent = await SentAsync("/\r\n", FileSystem());

        Assert.Contains("file.txt", Utf8(sent));
        AssertNothingPlanted(sent);
    }

    private static UnitTestInMemoryContentFileSystem FileSystem() => new UnitTestInMemoryContentFileSystem()
        .AddDirectory(PlantedRoot)
        .AddDirectory(Path.Join(PlantedRoot, "sub"))
        .AddFile(Path.Join(PlantedRoot, "file.txt"), Ascii(FileBody), DateTimeOffset.UnixEpoch)
        .AddFile(Path.Join(PlantedRoot, ".hidden.txt"), Ascii("secret\n"), DateTimeOffset.UnixEpoch);

    private async Task<byte[]> SentAsync(string request, IContentFileSystem fileSystem)
    {
        var server = new GopherProtocolServer(new ContentStore(PlantedRoot, fileSystem, ContentExposureOptions.ServeEverythingInsideTheRoot));
        var connection = new InMemoryConnection(RecordedFixture.Whole(Ascii(request)));

        try
        {
            await server.ServeAsync(connection, Context(TimeProvider.System, new RecordingExchangeLog(), TestContext.CancellationToken));
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // The fault ends the exchange; what matters is every byte written before it.
        }

        return connection.WrittenBytes;
    }

    private static void AssertNothingPlanted(byte[] sent) =>
        Assert.IsFalse(PlantedPeerSecrets.ContainsAny(sent), "A byte sent to the peer held a planted value: " + Utf8(sent));
}
