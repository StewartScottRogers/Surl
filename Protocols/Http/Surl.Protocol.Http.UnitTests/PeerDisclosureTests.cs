using Surl.Content;
using Surl.PeerDisclosure;
using Surl.Protocol.Abstractions;
using static Surl.Protocol.Http.HttpServerHarness;

namespace Surl.Protocol.Http;

/// <summary>
/// NFR-019, ADR-0207 layer 2, for the http and https servers: a path, a user name, an exception message
/// and a version string planted behind the server's failure paths never reach a byte sent to the peer.
/// </summary>
[TestClass]
public sealed class PeerDisclosureTests
{
    private const string PlantedFailure = PlantedPeerSecrets.ExceptionMessage + " at " + PlantedPeerSecrets.WindowsPath + " and " + PlantedPeerSecrets.PosixPath + " for " + PlantedPeerSecrets.UserName;

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public Task MissingObject_UnderAPlantedPosixRoot_SendsNoPlantedValue() => AssertMissingObjectSendsNoPlantedValueAsync(PlantedPeerSecrets.PosixPath);

    /// <summary>A drive-letter root is a full path on Windows only; elsewhere the content store refuses it.</summary>
    [TestMethod]
    [OSCondition(OperatingSystems.Windows)]
    public Task MissingObject_UnderAPlantedWindowsRoot_SendsNoPlantedValue() => AssertMissingObjectSendsNoPlantedValueAsync(PlantedPeerSecrets.WindowsPath);

    private async Task AssertMissingObjectSendsNoPlantedValueAsync(string root)
    {
        var fileSystem = new UnitTestInMemoryContentFileSystem().AddDirectory(root);

        var connection = await ServeAsync(root, fileSystem, new AnonymousAuthenticationPolicy(), "GET /missing HTTP/1.1\r\nHost: h\r\n\r\n");

        AssertNothingPlanted(connection);
    }

    [TestMethod]
    [DataRow("GET")]
    [DataRow("HEAD")]
    public async Task InternalFaultCarryingPlantedValues_SendsNoPlantedValue(string method)
    {
        var fileSystem = new UnitTestThrowingContentFileSystem(Root, new IOException(PlantedFailure));

        var connection = await ServeAsync(Root, fileSystem, new AnonymousAuthenticationPolicy(), $"{method} /file.txt HTTP/1.1\r\nHost: h\r\n\r\n");

        AssertNothingPlanted(connection);
    }

    [TestMethod]
    [DataRow(nameof(UnitTestInMemoryContentFileSystem.GetFileLength))]
    [DataRow(nameof(UnitTestInMemoryContentFileSystem.GetLastWriteTimeUtc))]
    [DataRow(nameof(UnitTestInMemoryContentFileSystem.OpenFileForAsyncRead))]
    public async Task UnreadableFile_FailingWithPlantedValues_SendsNoPlantedValue(string failingMember)
    {
        var fileSystem = StandardFileSystem().FailOn(Path.Join(Root, "file.txt"), failingMember, new UnauthorizedAccessException(PlantedFailure));

        var connection = await ServeAsync(Root, fileSystem, new AnonymousAuthenticationPolicy(), "GET /file.txt HTTP/1.1\r\nHost: h\r\n\r\n");

        AssertNothingPlanted(connection);
    }

    [TestMethod]
    [DataRow(HttpAuthenticationOutcome.Challenge)]
    [DataRow(HttpAuthenticationOutcome.Forbidden)]
    public async Task RefusedLogin_ByAnAccountNamedWithThePlantedUser_SendsNoPlantedValue(HttpAuthenticationOutcome outcome)
    {
        var policy = new UnitTestAuthenticationPolicy(_ => new HttpAuthenticationVerdict(outcome, ["Basic realm=\"surl\""], PlantedPeerSecrets.UserName));

        var connection = await ServeAsync(Root, StandardFileSystem(), policy, $"GET /file.txt HTTP/1.1\r\nHost: h\r\nAuthorization: Basic {PlantedPeerSecrets.UserName}\r\n\r\n");

        AssertNothingPlanted(connection);
    }

    [TestMethod]
    public async Task RequestHeadOverTheLimit_SendsNoPlantedValue()
    {
        var limits = ExchangeLimits.Default with { MaxRequestHeadBytes = 40 };

        var connection = await ServeAsync(Root, StandardFileSystem(), new AnonymousAuthenticationPolicy(), "GET /file.txt HTTP/1.1\r\nHost: h\r\nX-Pad: aaaaaaaaaaaaaaaa\r\n\r\n", limits);

        AssertNothingPlanted(connection);
    }

    [TestMethod]
    public async Task UploadOverTheLimit_SendsNoPlantedValue()
    {
        var limits = ExchangeLimits.Default with { MaxUploadBytes = 1024 };

        var connection = await ServeAsync(Root, StandardFileSystem(), new AnonymousAuthenticationPolicy(), "POST /file.txt HTTP/1.1\r\nHost: h\r\nContent-Length: 2048\r\n\r\n", limits, peerHalfCloses: false);

        AssertNothingPlanted(connection);
    }

    private async Task<InMemoryConnection> ServeAsync(
        string root, IContentFileSystem fileSystem, IAuthenticationPolicy policy, string request, ExchangeLimits? limits = null, bool peerHalfCloses = true)
    {
        var connection = new InMemoryConnection([Ascii(request)], peerHalfClosesWhenExhausted: peerHalfCloses);
        var clock = new ManualTimeProvider(Now);
        var server = new HttpProtocolServer(new ContentStore(root, fileSystem, ContentExposureOptions.ServeEverythingInsideTheRoot), policy);

        var serving = server.ServeAsync(connection, Context(new RecordingExchangeLog(), clock, TestContext.CancellationToken, limits));
        await (peerHalfCloses ? serving : AdvanceUntilCompletedAsync(clock, serving));

        return connection;
    }

    private static void AssertNothingPlanted(InMemoryConnection connection) =>
        Assert.IsFalse(PlantedPeerSecrets.ContainsAny(connection.WrittenBytes), "A planted value reached the peer: " + Latin1(connection.WrittenBytes));
}
