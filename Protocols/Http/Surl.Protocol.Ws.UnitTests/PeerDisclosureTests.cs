using Surl.Content;
using Surl.PeerDisclosure;
using Surl.Protocol.Abstractions;
using static Surl.Protocol.Ws.WsServerHarness;

namespace Surl.Protocol.Ws;

/// <summary>
/// NFR-019, ADR-0207 layer 2, for the ws and wss servers: a path, a user name, an exception message and a
/// version string planted behind the server's failure paths never reach a byte sent to the peer.
/// </summary>
[TestClass]
public sealed class PeerDisclosureTests
{
    private const string PlantedFailure = PlantedPeerSecrets.ExceptionMessage + " at " + PlantedPeerSecrets.WindowsPath + " and " + PlantedPeerSecrets.PosixPath + " for " + PlantedPeerSecrets.UserName;

    public TestContext TestContext { get; set; } = null!;

    public static IEnumerable<string> PlantedRoots => [PlantedPeerSecrets.WindowsPath, PlantedPeerSecrets.PosixPath];

    [TestMethod]
    [DynamicData(nameof(PlantedRoots))]
    public async Task MissingObject_UnderAPlantedRoot_SendsNoPlantedValue(string root)
    {
        var fileSystem = new UnitTestInMemoryContentFileSystem().AddDirectory(root);
        var request = RecordedUpgradeRequestWith("GET /chat ", "GET /missing ");

        var connection = await ServeAsync(root, fileSystem, new AnonymousAuthenticationPolicy(), request);

        AssertNothingPlanted(connection);
    }

    [TestMethod]
    [DataRow("OpenFileForAsyncRead")]
    [DataRow("GetFileLength")]
    [DataRow("GetLastWriteTimeUtc")]
    public async Task UnreadableFile_FailingWithPlantedValues_SendsNoPlantedValue(string failingMember)
    {
        var fileSystem = StandardFileSystem().FailOn(Path.Join(Root, "chat"), failingMember, new IOException(PlantedFailure));

        var connection = await ServeAsync(Root, fileSystem, new AnonymousAuthenticationPolicy(), RecordedUpgradeRequestWith("GET /chat ", "GET /chat "));

        AssertNothingPlanted(connection);
    }

    [TestMethod]
    public async Task UnlistableDirectory_FailingWithPlantedValues_SendsNoPlantedValue()
    {
        var fileSystem = new UnitTestThrowingContentFileSystem(Root, new UnauthorizedAccessException(PlantedFailure));

        var connection = await ServeAsync(Root, fileSystem, new AnonymousAuthenticationPolicy(), RecordedUpgradeRequestWith("GET /chat ", "GET /sub/ "), listDirectories: true);

        AssertNothingPlanted(connection);
    }

    [TestMethod]
    [DataRow(HttpAuthenticationOutcome.Challenge)]
    [DataRow(HttpAuthenticationOutcome.Forbidden)]
    public async Task RefusedLogin_ByAnAccountNamedWithThePlantedUser_SendsNoPlantedValue(HttpAuthenticationOutcome outcome)
    {
        var policy = new UnitTestAuthenticationPolicy(_ => new HttpAuthenticationVerdict(outcome, ["Basic realm=\"surl\""], PlantedPeerSecrets.UserName));
        var request = RecordedUpgradeRequestWith("Connection: Upgrade\r\n", $"Connection: Upgrade\r\nAuthorization: Basic {PlantedPeerSecrets.UserName}\r\n");

        var connection = await ServeAsync(Root, StandardFileSystem(), policy, request);

        AssertNothingPlanted(connection);
    }

    [TestMethod]
    public async Task RequestHeadOverTheLimit_SendsNoPlantedValue()
    {
        var limits = ExchangeLimits.Default with { MaxRequestHeadBytes = 64 };

        var connection = await ServeAsync(Root, StandardFileSystem(), new AnonymousAuthenticationPolicy(), RecordedUpgradeRequestWith("GET /chat ", "GET /chat "), limits: limits);

        AssertNothingPlanted(connection);
    }

    private async Task<InMemoryConnection> ServeAsync(
        string root, IContentFileSystem fileSystem, IAuthenticationPolicy policy, byte[] request, ExchangeLimits? limits = null, bool listDirectories = false)
    {
        var connection = new InMemoryConnection([request]);
        var server = new WsProtocolServer(new ContentStore(root, fileSystem, new ContentExposureOptions { ListDirectories = listDirectories }), policy);

        try
        {
            await WithinTimeout(server.ServeAsync(connection, Context(new RecordingExchangeLog(), new ManualTimeProvider(Now), TestContext.CancellationToken, limits)));
        }
        catch (IOException)
        {
            // A store fault the server does not answer escapes to its host, which closes the connection: the peer is
            // told nothing, and what was written before it is what this class checks.
        }

        return connection;
    }

    private static void AssertNothingPlanted(InMemoryConnection connection) =>
        Assert.IsFalse(PlantedPeerSecrets.ContainsAny(connection.WrittenBytes), "A planted value reached the peer: " + Latin1(connection.WrittenBytes));
}
