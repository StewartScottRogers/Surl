using Surl.Content;
using Surl.PeerDisclosure;
using Surl.Protocol.Abstractions;
using static Surl.Protocol.Tftp.UploadExchange;

namespace Surl.Protocol.Tftp;

/// <summary>
/// NFR-019, ADR-0207 layer 2: the planted path, user name, exception message and version string reach no
/// datagram the TFTP server sends a peer, on a refused or missing request, a file that fails to read or
/// write, and an upload over the limit. TFTP has no login. The served root carries the planted user name.
/// </summary>
[TestClass]
public sealed class PeerDisclosureTests
{
    private static readonly string PlantedRoot = Path.Join(Path.GetTempPath(), PlantedPeerSecrets.UserName, "planted-secret-folder");

    private static readonly string PlantedFailureText =
        $"{PlantedPeerSecrets.ExceptionMessage} {PlantedPeerSecrets.WindowsPath} {PlantedPeerSecrets.PosixPath} {PlantedPeerSecrets.UserName} {PlantedPeerSecrets.VersionString}";

    private static readonly byte[] FullBlock = new byte[512];

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public async Task MissingFile_HoldsNoPlantedValue()
    {
        var flow = await ServeAsync(Store(FileSystem()), TftpProtocolServerTests.ReadRequest("absent.txt"), []);

        AssertNothingPlanted(flow, 1);
    }

    [TestMethod]
    public async Task RefusedUpload_HoldsNoPlantedValue()
    {
        var flow = await ServeAsync(Store(FileSystem(), allowUploads: false), WriteRequest("up.txt"), []);

        AssertNothingPlanted(flow, 1);
    }

    [TestMethod]
    public async Task IllegalOperation_HoldsNoPlantedValue()
    {
        var flow = await ServeAsync(Store(FileSystem()), [0, 9, 0, 0], []);

        AssertNothingPlanted(flow, 1);
    }

    [TestMethod]
    [DataRow(typeof(IOException))]
    [DataRow(typeof(UnauthorizedAccessException))]
    [DataRow(typeof(InvalidOperationException))]
    public async Task UnreadableFile_HoldsNoPlantedValue(Type failureType)
    {
        var failure = (Exception)Activator.CreateInstance(failureType, PlantedFailureText)!;
        var store = Store(new UnitTestUnreadableContentFileSystem(FileSystem(), failure));

        var flow = await ServeAsync(store, TftpProtocolServerTests.ReadRequest("file.txt"), []);

        AssertNothingPlanted(flow, 0);
    }

    [TestMethod]
    [DataRow(typeof(IOException))]
    [DataRow(typeof(UnauthorizedAccessException))]
    [DataRow(typeof(InvalidOperationException))]
    public async Task UploadWhoseFileCannotBeCreated_HoldsNoPlantedValue(Type failureType)
    {
        var failure = (Exception)Activator.CreateInstance(failureType, PlantedFailureText)!;
        var fileSystem = new UnitTestInMemoryContentFileSystem { CreateFailure = failure }.AddDirectory(PlantedRoot);

        var flow = await ServeAsync(Store(fileSystem), WriteRequest("up.txt"), [ScriptedDatagramFlow.Datagram(Data(1, FullBlock))]);

        AssertNothingPlanted(flow, 0);
    }

    [TestMethod]
    [DataRow(typeof(IOException))]
    [DataRow(typeof(InvalidOperationException))]
    public async Task UploadWhoseFileCannotBeWritten_HoldsNoPlantedValue(Type failureType)
    {
        var failure = (Exception)Activator.CreateInstance(failureType, PlantedFailureText)!;
        var fileSystem = new UnitTestInMemoryContentFileSystem { WriteFailure = failure }.AddDirectory(PlantedRoot);

        var flow = await ServeAsync(Store(fileSystem), WriteRequest("up.txt"), [ScriptedDatagramFlow.Datagram(Data(1, FullBlock)), ScriptedDatagramFlow.Datagram(Data(2, "end"u8.ToArray()))]);

        AssertNothingPlanted(flow, 0);
    }

    [TestMethod]
    public async Task UploadOverTheLimit_HoldsNoPlantedValue()
    {
        var flow = await ServeAsync(
            Store(FileSystem(), maxUploadBytes: 512),
            WriteRequest("up.txt"),
            [ScriptedDatagramFlow.Datagram(Data(1, FullBlock)), ScriptedDatagramFlow.Datagram(Data(2, FullBlock))]);

        AssertNothingPlanted(flow, 1);
    }

    [TestMethod]
    [DataRow(ConnectionRefusal.TooManyConnections)]
    [DataRow(ConnectionRefusal.TooManyConnectionsFromAddress)]
    public async Task ConnectionRefusal_HoldsNoPlantedValue(ConnectionRefusal refusal)
    {
        var flow = new ScriptedDatagramFlow(TftpProtocolServerTests.ReadRequest("file.txt"), new ManualTimeProvider(), []);

        await new TftpProtocolServer(Store(FileSystem())).WriteRefusalAsync(flow, refusal, TestContext.CancellationToken);

        AssertNothingPlanted(flow, 1);
    }

    private static UnitTestInMemoryContentFileSystem FileSystem() => new UnitTestInMemoryContentFileSystem()
        .AddDirectory(PlantedRoot)
        .AddFile(Path.Join(PlantedRoot, "file.txt"), "Hello from Surl.\n"u8.ToArray(), DateTimeOffset.UnixEpoch);

    private static ContentStore Store(IContentFileSystem fileSystem, bool allowUploads = true, long maxUploadBytes = ContentExposureOptions.DefaultMaxUploadBytes) =>
        new(PlantedRoot, fileSystem, new ContentExposureOptions { AllowUploads = allowUploads, MaxUploadBytes = maxUploadBytes });

    private static async Task<ScriptedDatagramFlow> ServeAsync(ContentStore store, byte[] firstDatagram, IEnumerable<ScriptedDatagramFlow.Step> script)
    {
        var clock = new ManualTimeProvider();
        var flow = new ScriptedDatagramFlow(firstDatagram, clock, script);

        try
        {
            await new TftpProtocolServer(store).ServeAsync(flow, Context(new RecordingExchangeLog(), clock));
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            // The fault ends the exchange; what matters is every datagram sent before it.
        }

        return flow;
    }

    private static void AssertNothingPlanted(ScriptedDatagramFlow flow, int minimumDatagrams)
    {
        Assert.IsGreaterThanOrEqualTo(minimumDatagrams, flow.Sent.Count, "The scenario sent no datagram.");
        foreach (var datagram in flow.SentBytes)
        {
            Assert.IsFalse(PlantedPeerSecrets.ContainsAny(datagram), "A datagram sent to the peer held a planted value.");
        }
    }
}
