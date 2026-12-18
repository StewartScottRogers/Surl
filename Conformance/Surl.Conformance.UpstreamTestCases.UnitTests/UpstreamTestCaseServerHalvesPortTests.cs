using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Surl.Networking;

namespace Surl.Conformance.UpstreamTestCases;

/// <summary>BL-2912: two cases running at once never share a port, so one case's curl cannot reach another case's server half.</summary>
[TestClass]
public sealed class UpstreamTestCaseServerHalvesPortTests
{
    [TestMethod]
    public async Task StartAsync_RegistryRefusesTheFirstDraws_DrawsAgainUntilItHoldsThePorts()
    {
        var tls = SelfSignedSettings();
        var registry = new RefuseFirstDrawsRegistry(2);

        await using var halves = await UpstreamTestCaseServerHalves.StartAsync(tls, tls, null, null, registry, CancellationToken.None);

        Assert.AreEqual(3, registry.Asked);
        Assert.AreEqual(1, registry.Held.Count);
        Assert.IsTrue(registry.Held[0].Contains(halves.HttpPort));
    }

    [TestMethod]
    public async Task StartAsync_TwoCasesAtOnce_ShareNoPort()
    {
        var tls = SelfSignedSettings();
        var registry = new RefuseFirstDrawsRegistry(0);

        await using var first = await UpstreamTestCaseServerHalves.StartAsync(tls, tls, null, null, registry, CancellationToken.None);
        await using var second = await UpstreamTestCaseServerHalves.StartAsync(tls, tls, null, null, registry, CancellationToken.None);

        Assert.AreEqual(2, registry.Held.Count);
        Assert.IsFalse(registry.Held[0].Overlaps(registry.Held[1]));
        Assert.AreNotEqual(first.HttpPort, second.HttpIPv6Port);
        Assert.AreNotEqual(second.HttpPort, first.HttpIPv6Port);
    }

    [TestMethod]
    public async Task DisposeAsync_ReleasesThePortsTheCaseHeld()
    {
        var tls = SelfSignedSettings();
        var registry = new UpstreamTestCasePortRegistry();
        var halves = await UpstreamTestCaseServerHalves.StartAsync(tls, tls, null, null, registry, CancellationToken.None);
        var port = halves.HttpPort;

        await halves.DisposeAsync();

        Assert.IsTrue(registry.TryHold([port]));
    }

    [TestMethod]
    public async Task StartAsync_AListenerCannotBind_TheErrorNamesItsSchemeTransportAndAddress()
    {
        var tls = SelfSignedSettings();
        var occupied = Path.Combine(Path.GetTempPath(), "surl-bl2918-" + Path.GetRandomFileName());
        await File.WriteAllTextAsync(occupied, string.Empty);
        try
        {
            var failure = await Assert.ThrowsExactlyAsync<InvalidOperationException>(async () =>
                await UpstreamTestCaseServerHalves.StartAsync(tls, tls, occupied, null, new UpstreamTestCasePortRegistry(), CancellationToken.None));

            StringAssert.Contains(failure.Message, "BindFailed");
            StringAssert.Contains(failure.Message, "The http listener over Unix socket on " + occupied + " could not bind");
        }
        finally
        {
            File.Delete(occupied);
        }
    }

    private static ServerTlsSettings SelfSignedSettings()
    {
        using var key = ECDsa.Create();
        var request = new CertificateRequest("CN=localhost", key, HashAlgorithmName.SHA256);
        using var issued = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(1));

        return new ServerTlsSettings(issued, [], [], TimeProvider.System);
    }

    private sealed class RefuseFirstDrawsRegistry(int refusals) : UpstreamTestCasePortRegistry
    {
        public int Asked { get; private set; }

        public List<HashSet<int>> Held { get; } = [];

        public override bool TryHold(IEnumerable<int> ports)
        {
            Asked++;
            if (Asked <= refusals || !base.TryHold(ports))
            {
                return false;
            }

            Held.Add([.. ports.Where(port => port != 0)]);
            return true;
        }
    }
}
