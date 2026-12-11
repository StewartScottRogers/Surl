using Surl.Content;
using Surl.PeerDisclosure;
using Surl.Protocol.Abstractions;
using static Surl.Protocol.Dict.DictTestExchange;

namespace Surl.Protocol.Dict;

/// <summary>
/// NFR-019, ADR-0207 layer 2: the planted path, user name, exception message and version string
/// reach no byte the DICT server sends a peer, on a refused command, a missing or unreadable
/// definition, an internal fault and a limit refusal. The served root itself carries the planted
/// user name, so any reply that named a path would hold it.
/// </summary>
[TestClass]
public sealed class PeerDisclosureTests
{
    private static readonly string PlantedRoot = Path.Join(Path.GetTempPath(), PlantedPeerSecrets.UserName, "planted-secret-folder");

    private static readonly string PlantedFailureText =
        $"{PlantedPeerSecrets.ExceptionMessage} {PlantedPeerSecrets.WindowsPath} {PlantedPeerSecrets.PosixPath} {PlantedPeerSecrets.UserName} {PlantedPeerSecrets.VersionString}";

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public async Task Banner_HoldsNoPlantedValue()
    {
        var sent = await SentAsync("QUIT\r\n");

        AssertNothingPlanted(sent, "220 ");
    }

    [TestMethod]
    public async Task RefusedCommands_HoldNoPlantedValue()
    {
        var sent = await SentAsync("AUTH user digest\r\nNOSUCH\r\nDEFINE\r\nDEFINE nosuchdatabase hello\r\nMATCH ! nosuchstrategy hello\r\nQUIT\r\n");

        AssertNothingPlanted(sent, "502 ");
    }

    [TestMethod]
    public async Task MissingDefinition_HoldsNoPlantedValue()
    {
        var sent = await SentAsync("DEFINE ! absent\r\nMATCH ! exact absent\r\nQUIT\r\n");

        AssertNothingPlanted(sent, "552 ");
    }

    [TestMethod]
    [DataRow(typeof(IOException))]
    [DataRow(typeof(UnauthorizedAccessException))]
    public async Task UnreadableDefinition_HoldsNoPlantedValue(Type failureType)
    {
        var failure = (Exception)Activator.CreateInstance(failureType, PlantedFailureText)!;
        var fileSystem = FileSystem().AddUnreadableFile(Path.Join(PlantedRoot, "unreadable"), failure);

        var sent = await SentAsync("DEFINE ! unreadable\r\nSTATUS\r\n", fileSystem);

        AssertNothingPlanted(sent, "150 ");
    }

    [TestMethod]
    public async Task LineOverTheLimit_HoldsNoPlantedValue()
    {
        var sent = await SentAsync("DEFINE ! " + new string('x', 9000) + "\r\n");

        AssertNothingPlanted(sent, "500 line too long");
    }

    [TestMethod]
    [DataRow(ConnectionRefusal.TooManyConnections)]
    [DataRow(ConnectionRefusal.TooManyConnectionsFromAddress)]
    public async Task ConnectionRefusal_HoldsNoPlantedValue(ConnectionRefusal refusal)
    {
        var connection = new InMemoryConnection([]);

        await Server(FileSystem()).WriteRefusalAsync(connection, refusal, TestContext.CancellationToken);

        AssertNothingPlanted(connection.WrittenBytes, "420 ");
    }

    private static UnitTestInMemoryContentFileSystem FileSystem() => new UnitTestInMemoryContentFileSystem()
        .AddDirectory(PlantedRoot)
        .AddFile(Path.Join(PlantedRoot, "hello"), "A greeting.\n"u8.ToArray(), DateTimeOffset.UnixEpoch);

    private static DictProtocolServer Server(UnitTestInMemoryContentFileSystem fileSystem) =>
        new(new ContentStore(PlantedRoot, fileSystem, ContentExposureOptions.ServeEverythingInsideTheRoot));

    private async Task<byte[]> SentAsync(string request, UnitTestInMemoryContentFileSystem? fileSystem = null)
    {
        var connection = new InMemoryConnection(Ascii(request));

        await Server(fileSystem ?? FileSystem()).ServeAsync(connection, Context(new ManualTimeProvider(), TestContext.CancellationToken));

        return connection.WrittenBytes;
    }

    private static void AssertNothingPlanted(byte[] sent, string expectedText)
    {
        Assert.Contains(expectedText, Utf8(sent), "The scenario did not reach the reply under test.");
        Assert.IsFalse(PlantedPeerSecrets.ContainsAny(sent), "A byte sent to the peer held a planted value: " + Utf8(sent));
    }
}
