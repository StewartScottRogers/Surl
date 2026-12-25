using System.IO.Pipes;
using System.Net.Security;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using Surl.Protocol.Abstractions;

namespace Surl.Networking;

/// <summary>
/// A cancelled read of a named pipe connection (BL-3012): .NET does not say a <c>PipeStream</c> may
/// be read again after one of its reads was cancelled, so an accepted pipe instance is never given a
/// token that can cancel one, and closing still ends the client's stream. The first test runs everywhere, over an in-memory stream; the rest use real pipes, on Windows.
/// </summary>
[TestClass]
public sealed class NamedPipeCancelledReadTests
{
    private static readonly FixedTimeProvider Time = new(TestCertificates.Now);

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public async Task ReadAsync_Cancelled_CancelsNothingOnThePipeAndTheNextReadGetsTheBytes()
    {
        var (instance, client) = InMemoryDuplexStream.CreatePair();
        await using var connection = NamedPipeConnectionListener.ConnectionOver(
            instance, new NamedPipePeer("a"), new PipeLikeControl(instance), null, Time);

        await CancelAReadAsync(connection);
        await client.WriteAsync("ping"u8.ToArray(), TestContext.CancellationToken);

        Assert.AreEqual("ping", await ReadTextAsync(connection, 4));
        Assert.AreEqual(0, instance.CancelledReadCount);
        client.CompleteWrites();
    }

    [TestMethod]
    [OSCondition(OperatingSystems.Windows)]
    [DataRow(false)]
    [DataRow(true)]
    public async Task DisposeAsync_AfterACancelledRead_TheClientGetsTheReplyAndThenTheEnd(bool clientClosesFirst)
    {
        var name = NewPipeName();
        await using var listener = await NamedPipeConnectionListener.StartAsync(PipeListenUrl(name), null, TestContext.CancellationToken);
        await using var client = await ConnectAsync(name);
        var connection = await listener.AcceptAsync(TestContext.CancellationToken);
        await CancelAReadAsync(connection);
        await connection.WriteAsync("bye"u8.ToArray(), TestContext.CancellationToken);

        if (clientClosesFirst)
        {
            var reply = new byte[3];
            await client.ReadExactlyAsync(reply, TestContext.CancellationToken);
            await client.DisposeAsync();
            await connection.DisposeAsync();
            Assert.AreEqual("bye", Encoding.ASCII.GetString(reply));
            return;
        }

        // The client never closes, so the close happens at the lingering time with the read unfinished.
        var disposing = connection.DisposeAsync().AsTask();
        var seen = new MemoryStream();
        await client.CopyToAsync(seen, TestContext.CancellationToken);
        await disposing;

        Assert.AreEqual("bye", Encoding.ASCII.GetString(seen.ToArray()));
    }

    [TestMethod]
    [OSCondition(OperatingSystems.Windows)]
    public async Task UpgradeToTlsAsync_OverAPipe_ACancelledReadLosesNothing()
    {
        var name = NewPipeName();
        using var certificate = TestCertificates.CreateEcdsaServerCertificate();
        using var settings = new ServerTlsSettings(certificate, [], [], Time);
        await using var listener = await NamedPipeConnectionListener.StartAsync(
            new ListenUrl("https", "localhost", 443) { NamedPipe = new NamedPipeAddress(name) }, settings, TestContext.CancellationToken);
        await using var pipe = await ConnectAsync(name);
        await using var connection = await listener.AcceptAsync(TestContext.CancellationToken);
        var upgrade = connection.UpgradeToTlsAsync(TestContext.CancellationToken).AsTask();
        await using var client = new SslStream(pipe, leaveInnerStreamOpen: true);
        await client.AuthenticateAsClientAsync(
            new SslClientAuthenticationOptions
            {
                TargetHost = "localhost",
                RemoteCertificateValidationCallback = (_, _, _, _) => true,
                CertificateRevocationCheckMode = X509RevocationMode.NoCheck,
            },
            TestContext.CancellationToken);
        await upgrade;

        await CancelAReadAsync(connection);
        await client.WriteAsync("ping"u8.ToArray(), TestContext.CancellationToken);

        Assert.AreEqual("ping", await ReadTextAsync(connection, 4));
    }

    private static string NewPipeName() => "surl-test-" + Guid.NewGuid().ToString("N");

    private static ListenUrl PipeListenUrl(string name) =>
        new("http", "localhost", 80) { NamedPipe = new NamedPipeAddress(name) };

    private async Task<NamedPipeClientStream> ConnectAsync(string name)
    {
        var client = new NamedPipeClientStream(".", name, PipeDirection.InOut, PipeOptions.Asynchronous);
        await client.ConnectAsync(TestContext.CancellationToken);

        return client;
    }

    private async Task CancelAReadAsync(IConnection connection)
    {
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CancellationToken);
        var read = connection.ReadAsync(new byte[16], cancellation.Token).AsTask();
        Assert.IsFalse(read.IsCompleted);

        await cancellation.CancelAsync();

        await Assert.ThrowsAsync<OperationCanceledException>(() => read);
    }

    private async Task<string> ReadTextAsync(IConnection connection, int count)
    {
        var buffer = new byte[count];

        for (var filled = 0; filled < count;)
        {
            var read = await connection.ReadAsync(buffer.AsMemory(filled), TestContext.CancellationToken);
            Assert.AreNotEqual(0, read, "The connection ended early.");
            filled += read;
        }

        return Encoding.ASCII.GetString(buffer);
    }

    // As NamedPipeTransportControl: no half-close, and a reset closes the instance.
    private sealed class PipeLikeControl(Stream instance) : IConnectionTransportControl
    {
        public void ShutdownSend()
        {
        }

        public void ResetAndClose() => instance.Dispose();
    }
}
