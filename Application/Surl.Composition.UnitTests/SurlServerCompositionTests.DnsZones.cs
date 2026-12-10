using Surl.Cli;
using Surl.Content;
using Surl.Extended.Protocol.DnsQuery;
using Surl.Protocol.Abstractions;

namespace Surl.Composition;

public sealed partial class SurlServerCompositionTests
{
    private static readonly string DnsZoneFolderUnderServed = Path.Join(Path.GetFullPath("served"), ".surl", "dns");

    private static readonly byte[] ExampleZone =
        "$TTL 3600\n@ IN SOA ns.example.com. host.example.com. 1 7200 3600 1209600 300\nwww IN A 192.0.2.1\n"u8.ToArray();

    [TestMethod]
    public async Task ComposeAsync_ADataDirectoryWithAMalformedZoneFile_FailsWithCouldNotReadFile()
    {
        var seams = new StartTestSeams().Seams with { DataDirectoryFileSystem = FileSystemWithZone("example.com.zone", "not a zone\n"u8.ToArray()) };

        var start = await SurlServerComposition.ComposeAsync(
            StartTestSeams.Parse("--directory", "served", "http://127.0.0.1:0"), seams, TestContext.CancellationToken);

        Assert.IsNull(start.Serving);
        Assert.AreEqual(SurlExitCode.CouldNotReadFile, start.Failure!.ExitCode);
        StringAssert.StartsWith(start.Failure.Lines.Single(), $"(37) Could not read {Path.Join(DnsZoneFolderUnderServed, "example.com.zone")}: line 1: ");
    }

    [TestMethod]
    public async Task LoadServiceStateAsync_ADataDirectoryWithAZoneFile_HoldsItsZone()
    {
        var commandLine = new SurlCommandLine { DataDirectory = "served" };
        var policy = SurlServerComposition.ComposeUnservedProtocolServices(
            SurlServerComposition.ComposeContentStore(commandLine, TimeProvider.System), TimeProvider.System).AuthenticationPolicy;

        var (state, failureMessage) = await SurlServerComposition.LoadServiceStateAsync(
            commandLine,
            FileSystemWithZone("example.com.zone", ExampleZone),
            policy,
            [],
            isTlsUpgradeAvailable: false,
            TimeProvider.System,
            DiscardingSurlEventPublisher.Instance,
            EmptyFaultPlan.Instance,
            TestContext.CancellationToken);

        Assert.IsNull(failureMessage);
        Assert.AreEqual("example.com.", state!.GetStore<Surl.Extended.Protocol.DnsQuery.DnsZoneSet>().Apexes.Single().ToString());
    }

    private static InMemoryContentFileSystem FileSystemWithZone(string fileName, byte[] content)
    {
        var fileSystem = new InMemoryContentFileSystem(TimeProvider.System);
        fileSystem.CreateDirectory(DnsZoneFolderUnderServed);
        using (var file = fileSystem.CreateFileForAsyncWrite(Path.Join(DnsZoneFolderUnderServed, fileName)))
        {
            file.Write(content);
        }

        return fileSystem;
    }
}
