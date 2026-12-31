using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Surl.Networking;

namespace Surl.Conformance.UpstreamTestCases;

/// <summary>BL-2912: two cases running at once never share a port; BL-2984: nor is a listener ever bound, even briefly, on another case's number.</summary>
/// <remarks>Another program, or a test running beside this one, may hold a drawn number, so any test here may need more than one draw; the last draw is the one in use (BL-3008).</remarks>
[TestClass]
public sealed class UpstreamTestCaseServerHalvesPortTests
{
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public async Task StartAsync_ListensOnlyOnTheNumbersTheRegistryGaveBeforeAnythingWasBound(bool isAFirstNumberInUse)
    {
        var tls = SelfSignedSettings();
        using var occupant = new TcpListener(IPAddress.Loopback, 0);
        occupant.Start();
        var registry = new RecordingRegistry(isAFirstNumberInUse ? ((IPEndPoint)occupant.LocalEndpoint).Port : 0);

        await using var halves = await UpstreamTestCaseServerHalves.StartAsync(tls, tls, null, null, registry, CancellationToken.None);

        var reserved = registry.Given[^1];
        int[] bound =
        [
            halves.HttpPort, halves.HttpIPv6Port, halves.HttpsPort, halves.FtpIPv6Port, halves.GopherIPv6Port,
            halves.ImapIPv6Port, halves.Pop3IPv6Port, halves.SmtpIPv6Port, halves.TftpPort, halves.DnsPort, halves.Http3Port, halves.RtspPort,
        ];
        CollectionAssert.IsSubsetOf(bound, reserved);
        Assert.AreEqual(bound.Length, bound.Distinct().Count());
    }

    [TestMethod]
    public async Task StartAsync_ANumberTheRegistryGaveIsInUse_DrawsAgain()
    {
        var tls = SelfSignedSettings();
        using var occupant = new TcpListener(IPAddress.Loopback, 0);
        occupant.Start();
        var registry = new RecordingRegistry(((IPEndPoint)occupant.LocalEndpoint).Port);

        await using var halves = await UpstreamTestCaseServerHalves.StartAsync(tls, tls, null, null, registry, CancellationToken.None);

        Assert.IsGreaterThan(1, registry.Given.Count);
        Assert.AreEqual(registry.Given[^1][0], halves.HttpPort);
    }

    [TestMethod]
    [OSCondition(OperatingSystems.Windows)]
    public async Task StartAsync_ANumberHeldExclusivelyOnTheWildcardAddress_DrawsAgain()
    {
        var tls = SelfSignedSettings();
        // Bound but never listening: the number is held, and Windows Firewall has nothing to ask about.
        using var occupant = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp) { ExclusiveAddressUse = true };
        occupant.Bind(new IPEndPoint(IPAddress.Any, 0));
        var registry = new RecordingRegistry(((IPEndPoint)occupant.LocalEndPoint!).Port);

        await using var halves = await UpstreamTestCaseServerHalves.StartAsync(tls, tls, null, null, registry, CancellationToken.None);

        Assert.IsGreaterThan(1, registry.Given.Count);
    }

    [TestMethod]
    public async Task StartAsync_TwoCasesAtOnce_ShareNoPort()
    {
        var tls = SelfSignedSettings();
        var registry = new RecordingRegistry();

        await using var first = await UpstreamTestCaseServerHalves.StartAsync(tls, tls, null, null, registry, CancellationToken.None);
        var heldByFirst = registry.Given[^1];
        await using var second = await UpstreamTestCaseServerHalves.StartAsync(tls, tls, null, null, registry, CancellationToken.None);

        Assert.IsFalse(heldByFirst.Intersect(registry.Given[^1]).Any());
        Assert.AreNotEqual(first.HttpPort, second.HttpIPv6Port);
        Assert.AreNotEqual(second.HttpPort, first.HttpIPv6Port);
    }

    [TestMethod]
    public async Task DisposeAsync_ReleasesThePortsTheCaseHeld()
    {
        var tls = SelfSignedSettings();
        var registry = new UpstreamTestCasePortRegistry();
        var halves = await UpstreamTestCaseServerHalves.StartAsync(tls, tls, null, null, registry, CancellationToken.None);

        await halves.DisposeAsync();

        Assert.HasCount(UpstreamTestCasePortRegistry.PortCount, registry.Reserve(UpstreamTestCasePortRegistry.PortCount));
    }

    // The draw whose first number another program holds: none, the first, or the last one StartAsync may make.
    [TestMethod]
    [DataRow(0)]
    [DataRow(1)]
    [DataRow(20)]
    public async Task StartAsync_AListenerCannotBind_TheErrorNamesItsSchemeTransportAndAddress(int drawWithAHeldNumber)
    {
        var tls = SelfSignedSettings();
        using var occupant = new TcpListener(IPAddress.Loopback, 0);
        occupant.Start();
        var registry = new RecordingRegistry(((IPEndPoint)occupant.LocalEndpoint).Port, drawWithAHeldNumber);
        var occupiedPath = Path.Combine(Path.GetTempPath(), "surl-bl2918-" + Path.GetRandomFileName());
        await File.WriteAllTextAsync(occupiedPath, string.Empty);
        try
        {
            var failure = await Assert.ThrowsExactlyAsync<InvalidOperationException>(async () =>
                await UpstreamTestCaseServerHalves.StartAsync(tls, tls, occupiedPath, null, registry, CancellationToken.None));

            StringAssert.Contains(failure.Message, "BindFailed");
            StringAssert.Contains(failure.Message, "The http listener over Unix socket on " + occupiedPath + " could not bind");
            // The Unix socket failure itself leads to no other draw, so the draws never run out.
            Assert.IsLessThan(20, registry.Given.Count);
        }
        finally
        {
            File.Delete(occupiedPath);
        }
    }

    private static ServerTlsSettings SelfSignedSettings()
    {
        using var key = ECDsa.Create();
        var request = new CertificateRequest("CN=localhost", key, HashAlgorithmName.SHA256);
        using var issued = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(1));

        return new ServerTlsSettings(issued, [], [], TimeProvider.System);
    }

    // Records what it gave; one draw, the first by default, starts with the occupied number, when there is one.
    private sealed class RecordingRegistry(int occupied = 0, int occupiedDraw = 1) : UpstreamTestCasePortRegistry
    {
        public List<int[]> Given { get; } = [];

        public override int[] Reserve(int count)
        {
            var reserved = base.Reserve(count);
            if (occupied != 0 && Given.Count == occupiedDraw - 1)
            {
                reserved[0] = occupied;
            }

            Given.Add(reserved);
            return reserved;
        }
    }
}
