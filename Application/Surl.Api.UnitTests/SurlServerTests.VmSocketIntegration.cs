using System.Buffers.Binary;
using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Text;
using Surl.Protocol.Abstractions;

namespace Surl.Api;

// BL-2848: the real Hyper-V socket and vsock listeners through Surl.Api (ADR-0218, decision 10 and amendment 2). These need a
// kernel module (Linux vsock_loopback) or a registered service GUID (Windows), so they are Integration tests, and each is
// Inconclusive, naming what is missing, when the machine cannot bind. They never touch the registry: a service is registered
// by the machine's owner, by hand (Documentation\Wiki\Testing-On-A-Real-VM.md).
public sealed partial class SurlServerTests
{
    private const string VmSocketHttpRequest = "GET / HTTP/1.1\r\nHost: localhost\r\nConnection: close\r\n\r\n";

    /// <summary>The Hyper-V service the Windows test serves: the template GUID of port 2761 unless the owner names another.</summary>
    private const string HyperVServiceVariable = "SURL_TEST_HYPERV_SERVICE";

    private static readonly TimeSpan VmSocketTestTimeout = TimeSpan.FromSeconds(30);

    // ---- Linux: vsock loopback (CID 1) ----

    [TestMethod]
    [OSCondition(OperatingSystems.Linux)]
    [TestCategory("Integration")]
    public async Task StartAsync_VsockLocalOnAnyPortOnLinux_AnswersAnHttpExchangeOverCidOne()
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CancellationToken);
        timeout.CancelAfter(VmSocketTestTimeout);
        await using var server = await StartVmSocketOrInconclusiveAsync("vsock:local:*", timeout.Token);

        var statusLine = await GetStatusLineOverVsockAsync(server.BoundVmSocket!, timeout.Token);

        Assert.AreEqual("HTTP/1.1 ", statusLine);
        var exchange = await server.WaitForExchangeAsync(new SurlEventQuery(), VmSocketTestTimeout, timeout.Token);
        Assert.IsInstanceOfType<VmSocketPeer>(exchange.Client);
        Assert.StartsWith("vsock:1:", exchange.Client.ToString());
    }

    [TestMethod]
    [OSCondition(OperatingSystems.Linux)]
    [TestCategory("Integration")]
    public async Task StartAsync_TwentyVsockInstancesOnAnyPort_EachHasItsOwnPortAndAnswersItsOwnExchange()
    {
        const int instances = 20;
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CancellationToken);
        timeout.CancelAfter(VmSocketTestTimeout);
        var servers = new List<SurlServer>();
        try
        {
            for (var index = 0; index < instances; index++)
            {
                servers.Add(await StartVmSocketOrInconclusiveAsync("vsock:local:*", timeout.Token));
            }

            Assert.HasCount(instances, servers.Select(server => server.BoundVmSocket).Distinct(StringComparer.Ordinal).ToArray());
            foreach (var server in servers)
            {
                Assert.AreEqual("HTTP/1.1 ", await GetStatusLineOverVsockAsync(server.BoundVmSocket!, timeout.Token));
            }

            foreach (var server in servers)
            {
                var exchange = await server.WaitForExchangeAsync(new SurlEventQuery(), VmSocketTestTimeout, timeout.Token);
                Assert.IsNotNull(exchange);
                Assert.HasCount(1, server.Exchanges);
            }
        }
        finally
        {
            foreach (var server in servers)
            {
                await server.DisposeAsync();
            }
        }
    }

    // ---- Windows: Hyper-V loopback ----

    [TestMethod]
    [OSCondition(OperatingSystems.Windows)]
    [TestCategory("Integration")]
    public async Task StartAsync_HyperVLoopbackWithARegisteredService_AnswersAnHttpExchange()
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CancellationToken);
        timeout.CancelAfter(VmSocketTestTimeout);
        var serviceId = Environment.GetEnvironmentVariable(HyperVServiceVariable) is { Length: > 0 } named
            ? Guid.Parse(named)
            : VmSocketAddress.ServiceIdForPort(2761);
        await using var server = await StartVmSocketOrInconclusiveAsync($"hyperv:loopback:{serviceId:D}", timeout.Token);

        Assert.AreEqual($"hyperv:loopback:{serviceId:D}", server.BoundVmSocket);
        var statusLine = await GetStatusLineOverHyperVLoopbackAsync(serviceId, timeout.Token);

        Assert.AreEqual("HTTP/1.1 ", statusLine);
        var exchange = await server.WaitForExchangeAsync(new SurlEventQuery(), VmSocketTestTimeout, timeout.Token);
        Assert.IsInstanceOfType<VmSocketPeer>(exchange.Client);
    }

    // ---- shared ----

    private static async Task<SurlServer> StartVmSocketOrInconclusiveAsync(string vmSocket, CancellationToken cancellationToken)
    {
        var options = ApiTestSeams.Options("http://localhost/");
        options.VmSocket = vmSocket;
        options.RecordExchanges = true;
        try
        {
            return await SurlServer.StartAsync(options, cancellationToken);
        }
        catch (SurlServerStartException refusal) when (refusal.ExitCode == SurlExitCode.BindFailed)
        {
            Assert.Inconclusive(
                $"{vmSocket} cannot be bound here: {refusal.Lines[0]}. Linux needs 'modprobe vsock_loopback' (kernel 5.6 or later); "
                + "Windows needs Hyper-V and the service GUID registered under HKLM\\SOFTWARE\\Microsoft\\Windows NT\\CurrentVersion\\"
                + $"Virtualization\\GuestCommunicationServices (or {HyperVServiceVariable} naming one that is).");
            throw;
        }
    }

    private static async Task<string> GetStatusLineOverVsockAsync(string boundVmSocket, CancellationToken cancellationToken)
    {
        // vsock:<cid>:<port>, with the chosen port filled in.
        var parts = boundVmSocket.Split(':');
        var port = uint.Parse(parts[2], System.Globalization.CultureInfo.InvariantCulture);
        using var client = MakeLinuxVsockClient();
        await client.ConnectAsync(new TestVmSocketEndPoint(40, port, 1, Guid.Empty, Guid.Empty), cancellationToken);

        return await ExchangeAndReadStatusLineAsync(client, cancellationToken);
    }

    private static async Task<string> GetStatusLineOverHyperVLoopbackAsync(Guid serviceId, CancellationToken cancellationToken)
    {
        using var client = new Socket((AddressFamily)34, SocketType.Stream, (ProtocolType)1);
        try
        {
            await client.ConnectAsync(
                new TestVmSocketEndPoint(34, 0, 0, VmSocketAddress.LoopbackVmId, serviceId), cancellationToken);
        }
        catch (SocketException refusal)
        {
            Assert.Inconclusive(
                $"The Hyper-V loopback connect to service {serviceId:D} was refused ({refusal.SocketErrorCode}); the server bound, so "
                + "this machine does not complete a Hyper-V loopback connect (the service GUID must also be registered under "
                + "GuestCommunicationServices, which this test never does). Prove it by hand with a real VM.");
        }

        return await ExchangeAndReadStatusLineAsync(client, cancellationToken);
    }

    private static async Task<string> ExchangeAndReadStatusLineAsync(Socket client, CancellationToken cancellationToken)
    {
        await client.SendAsync(Encoding.ASCII.GetBytes(VmSocketHttpRequest), cancellationToken);
        var buffer = new byte[9];
        var filled = 0;
        while (filled < buffer.Length)
        {
            var count = await client.ReceiveAsync(buffer.AsMemory(filled), cancellationToken);
            Assert.AreNotEqual(0, count, "The server closed the connection before a status line arrived.");
            filled += count;
        }

        return Encoding.ASCII.GetString(buffer);
    }

    // The BCL socket constructor refuses AF_VSOCK, so the test's client wraps a descriptor from libc the way ADR-0218 amendment 2 does.
#pragma warning disable SYSLIB1054, CA5392
    [DllImport("libc", EntryPoint = "socket", SetLastError = true)]
    private static extern int NativeSocket(int domain, int type, int protocol);
#pragma warning restore SYSLIB1054, CA5392

    private static Socket MakeLinuxVsockClient()
    {
        const int streamCloseOnExecute = 1 | 0x80000;
        var descriptor = NativeSocket(40, streamCloseOnExecute, 0);
        if (descriptor < 0)
        {
            Assert.Inconclusive($"socket(AF_VSOCK) failed with errno {Marshal.GetLastPInvokeError()}; the vsock family is not available here.");
        }

        return new Socket(new SafeSocketHandle((IntPtr)descriptor, ownsHandle: true));
    }

    /// <summary>A <c>sockaddr_vm</c> (16 bytes) or <c>SOCKADDR_HV</c> (36 bytes), written byte for byte, hiding a Linux family from the BCL.</summary>
    private sealed class TestVmSocketEndPoint(int nativeFamily, uint port, uint cid, Guid vmId, Guid serviceId) : EndPoint
    {
        public override AddressFamily AddressFamily => nativeFamily == 40 ? AddressFamily.Unknown : (AddressFamily)nativeFamily;

        public override SocketAddress Serialize()
        {
            var socketAddress = new SocketAddress(AddressFamily.Unspecified, nativeFamily == 40 ? 16 : 36);
            var bytes = socketAddress.Buffer.Span;
            bytes.Clear();
            BinaryPrimitives.WriteUInt16LittleEndian(bytes, (ushort)nativeFamily);
            if (nativeFamily == 40)
            {
                BinaryPrimitives.WriteUInt32LittleEndian(bytes[4..], port);
                BinaryPrimitives.WriteUInt32LittleEndian(bytes[8..], cid);
            }
            else
            {
                vmId.TryWriteBytes(bytes.Slice(4, 16));
                serviceId.TryWriteBytes(bytes.Slice(20, 16));
            }

            return socketAddress;
        }

        public override EndPoint Create(SocketAddress socketAddress) => this;
    }
}
