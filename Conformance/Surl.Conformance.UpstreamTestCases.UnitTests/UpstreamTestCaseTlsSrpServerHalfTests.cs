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
        var half = UpstreamTestCaseTlsSrpServerHalf.Start(NoAccounts(), CancellationToken.None);

        await half.DisposeAsync();
        await half.DisposeAsync();
    }

    [TestMethod]
    public async Task DisposeAsync_AfterAConnectionWasAccepted_DoesNotThrow()
    {
        var half = UpstreamTestCaseTlsSrpServerHalf.Start(NoAccounts(), CancellationToken.None);
        using var client = new TcpClient();
        await client.ConnectAsync(IPAddress.Loopback, half.Port);

        await half.DisposeAsync();
    }
}
