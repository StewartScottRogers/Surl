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
    public async Task Start_ANumberTheRegistryGaveIsInUse_DrawsAgainAndListensOnTheNextPair()
    {
        using var occupant = new TcpListener(IPAddress.Loopback, 0);
        occupant.Start();
        var registry = new OccupiedFirstRegistry(((IPEndPoint)occupant.LocalEndpoint).Port, occupiedDraws: 1);

        await using var half = UpstreamTestCaseTlsSrpServerHalf.Start(NoAccounts(), registry, CancellationToken.None);

        // Another program may hold a drawn number too, so more than two draws are right (BL-3008, BL-3062).
        Assert.IsGreaterThan(1, registry.Given.Count);
        CollectionAssert.AreEqual(registry.Given[^1], new[] { half.Port, half.IPv6Port });
    }

    [TestMethod]
    [OSCondition(OperatingSystems.Windows)]
    public async Task Start_ANumberHeldExclusivelyOnTheWildcardAddress_DrawsAgain()
    {
        // Bound but never listening: the number is held, and Windows Firewall has nothing to ask about.
        using var occupant = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp) { ExclusiveAddressUse = true };
        occupant.Bind(new IPEndPoint(IPAddress.Any, 0));
        var registry = new OccupiedFirstRegistry(((IPEndPoint)occupant.LocalEndPoint!).Port, occupiedDraws: 1);

        await using var half = UpstreamTestCaseTlsSrpServerHalf.Start(NoAccounts(), registry, CancellationToken.None);

        Assert.IsGreaterThan(1, registry.Given.Count);
    }

    [TestMethod]
    public void Start_EveryDrawIsInUse_GivesUpAfterTheMostDraws()
    {
        using var occupant = new TcpListener(IPAddress.Loopback, 0);
        occupant.Start();
        var registry = new OccupiedFirstRegistry(((IPEndPoint)occupant.LocalEndpoint).Port, int.MaxValue);

        Assert.ThrowsExactly<SocketException>(() => UpstreamTestCaseTlsSrpServerHalf.Start(NoAccounts(), registry, CancellationToken.None));

        Assert.HasCount(20, registry.Given);
    }

    [TestMethod]
    public async Task DisposeAsync_ReleasesThePortsTheHalfHeld()
    {
        var registry = new UpstreamTestCasePortRegistry(0);
        var half = UpstreamTestCaseTlsSrpServerHalf.Start(NoAccounts(), registry, CancellationToken.None);

        await half.DisposeAsync();

        var all = registry.Reserve(UpstreamTestCasePortRegistry.PortCount);
        Assert.HasCount(UpstreamTestCasePortRegistry.PortCount, all);
    }

    // Gives the occupied number as the first of each of its first draws.
    private sealed class OccupiedFirstRegistry(int occupied, int occupiedDraws) : UpstreamTestCasePortRegistry
    {
        public List<int[]> Given { get; } = [];

        public override int[] Reserve(int count)
        {
            var reserved = base.Reserve(count);
            if (Given.Count < occupiedDraws)
            {
                reserved[0] = occupied;
            }

            Given.Add(reserved);
            return reserved;
        }
    }
}
