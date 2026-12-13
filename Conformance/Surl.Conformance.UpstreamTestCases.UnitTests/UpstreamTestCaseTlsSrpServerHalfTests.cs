using System.Net;
using System.Net.Sockets;
using Surl.TlsSrp;

namespace Surl.Conformance.UpstreamTestCases;

[TestClass]
public sealed class UpstreamTestCaseTlsSrpServerHalfTests
{
    private static TlsSrpAccounts NoAccounts() => new([], new byte[TlsSrpAccounts.SimulationSecretLength]);

    [TestMethod]
    public async Task DisposeAsync_CalledTwice_DoesNotThrow()
    {
        var half = UpstreamTestCaseTlsSrpServerHalf.Start(NoAccounts(), new UpstreamTestCasePortRegistry(), CancellationToken.None);

        await half.DisposeAsync();
        await half.DisposeAsync();
    }

    [TestMethod]
    public async Task DisposeAsync_AfterAConnectionWasAccepted_DoesNotThrow()
    {
        var half = UpstreamTestCaseTlsSrpServerHalf.Start(NoAccounts(), new UpstreamTestCasePortRegistry(), CancellationToken.None);
        using var client = new TcpClient();
        await client.ConnectAsync(IPAddress.Loopback, half.Port);

        await half.DisposeAsync();
    }

    [TestMethod]
    public async Task Start_RegistryRefusesTheFirstDraws_DrawsAgainUntilItHoldsThePorts()
    {
        var registry = new RefuseFirstDrawsRegistry(2);

        await using var half = UpstreamTestCaseTlsSrpServerHalf.Start(NoAccounts(), registry, CancellationToken.None);

        Assert.AreEqual(3, registry.Asked);
        Assert.IsTrue(registry.Held.Contains(half.Port));
        Assert.IsTrue(registry.Held.Contains(half.IPv6Port));
    }

    [TestMethod]
    public async Task Start_AnotherLiveCaseHoldsAPort_TheHalfNeverDrawsIt()
    {
        var registry = new UpstreamTestCasePortRegistry();
        await using var first = UpstreamTestCaseTlsSrpServerHalf.Start(NoAccounts(), registry, CancellationToken.None);
        await using var second = UpstreamTestCaseTlsSrpServerHalf.Start(NoAccounts(), registry, CancellationToken.None);

        var firstPorts = new HashSet<int> { first.Port, first.IPv6Port };
        Assert.IsFalse(firstPorts.Contains(second.Port));
        Assert.IsFalse(firstPorts.Contains(second.IPv6Port));
    }

    [TestMethod]
    public async Task Start_RegistryNeverAccepts_GivesUpAfterTheMostDrawsAndStillListens()
    {
        var registry = new RefuseFirstDrawsRegistry(int.MaxValue);

        var half = UpstreamTestCaseTlsSrpServerHalf.Start(NoAccounts(), registry, CancellationToken.None);
        using var client = new TcpClient();
        await client.ConnectAsync(IPAddress.Loopback, half.Port);
        await half.DisposeAsync();

        Assert.AreEqual(20, registry.Asked);
    }

    [TestMethod]
    public async Task DisposeAsync_ReleasesThePortsTheHalfHeld()
    {
        var registry = new UpstreamTestCasePortRegistry();
        var half = UpstreamTestCaseTlsSrpServerHalf.Start(NoAccounts(), registry, CancellationToken.None);
        var ports = new[] { half.Port, half.IPv6Port };

        await half.DisposeAsync();

        Assert.IsTrue(registry.TryHold(ports));
    }

    private sealed class RefuseFirstDrawsRegistry(int refusals) : UpstreamTestCasePortRegistry
    {
        public int Asked { get; private set; }

        public HashSet<int> Held { get; } = [];

        public override bool TryHold(IEnumerable<int> ports)
        {
            Asked++;
            if (Asked <= refusals || !base.TryHold(ports))
            {
                return false;
            }

            Held.UnionWith(ports);
            return true;
        }
    }
}
