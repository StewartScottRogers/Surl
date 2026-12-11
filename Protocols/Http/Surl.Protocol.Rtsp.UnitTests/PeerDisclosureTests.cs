using Surl.Content;
using Surl.PeerDisclosure;
using Surl.Protocol.Abstractions;
using static Surl.Protocol.Rtsp.RtspServerHarness;

namespace Surl.Protocol.Rtsp;

/// <summary>
/// NFR-019, ADR-0207 layer 2, for the rtsp server: a path, a user name, an exception message and a version
/// string planted behind the server's failure paths never reach a byte sent to the peer.
/// </summary>
[TestClass]
public sealed class PeerDisclosureTests
{
    private const string DescribeClip = "DESCRIBE rtsp://h/clip.bin RTSP/1.0\r\nCSeq: 1\r\n\r\n";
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

        var connection = await ServeAsync(root, fileSystem, new AnonymousAuthenticationPolicy(), DescribeClip);

        AssertNothingPlanted(connection);
    }

    [TestMethod]
    [DataRow(nameof(UnitTestInMemoryContentFileSystem.GetFileLength))]
    [DataRow(nameof(UnitTestInMemoryContentFileSystem.GetLastWriteTimeUtc))]
    [DataRow(nameof(UnitTestInMemoryContentFileSystem.OpenFileForAsyncRead))]
    public async Task UnreadableFile_FailingWithPlantedValues_SendsNoPlantedValue(string failingMember)
    {
        var fileSystem = StandardFileSystem().FailOn(Path.Join(Root, "clip.bin"), failingMember, new UnauthorizedAccessException(PlantedFailure));

        var connection = await ServeAsync(Root, fileSystem, new AnonymousAuthenticationPolicy(), DescribeClip);

        AssertNothingPlanted(connection);
    }

    [TestMethod]
    [DataRow(HttpAuthenticationOutcome.Challenge)]
    [DataRow(HttpAuthenticationOutcome.Forbidden)]
    public async Task RefusedLogin_ByAnAccountNamedWithThePlantedUser_SendsNoPlantedValue(HttpAuthenticationOutcome outcome)
    {
        var policy = new UnitTestAuthenticationPolicy(_ => new HttpAuthenticationVerdict(outcome, ["Basic realm=\"surl\""], PlantedPeerSecrets.UserName));
        var request = $"DESCRIBE rtsp://h/clip.bin RTSP/1.0\r\nCSeq: 1\r\nAuthorization: Basic {PlantedPeerSecrets.UserName}\r\n\r\n";

        var connection = await ServeAsync(Root, StandardFileSystem(), policy, request);

        AssertNothingPlanted(connection);
    }

    [TestMethod]
    public async Task RequestHeadOverTheLimit_SendsNoPlantedValue()
    {
        var limits = ExchangeLimits.Default with { MaxRequestHeadBytes = 16 };

        var connection = await ServeAsync(Root, StandardFileSystem(), new AnonymousAuthenticationPolicy(), DescribeClip, limits);

        AssertNothingPlanted(connection);
    }

    private async Task<InMemoryConnection> ServeAsync(
        string root, IContentFileSystem fileSystem, IAuthenticationPolicy policy, string request, ExchangeLimits? limits = null)
    {
        var connection = new InMemoryConnection([Ascii(request)]);
        var server = new RtspProtocolServer(new ContentStore(root, fileSystem, new ContentExposureOptions()), policy, new PatternRandomNumberGenerator());

        await server.ServeAsync(connection, Context(new RecordingExchangeLog(), new ManualTimeProvider(Now), TestContext.CancellationToken, limits));

        return connection;
    }

    private static void AssertNothingPlanted(InMemoryConnection connection) =>
        Assert.IsFalse(PlantedPeerSecrets.ContainsAny(connection.WrittenBytes), "A planted value reached the peer: " + Latin1(connection.WrittenBytes));
}
