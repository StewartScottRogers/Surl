using System.Net;
using System.Net.Security;
using System.Security.Authentication;
using Surl.Protocol.Abstractions;
using static Surl.Protocol.HttpProxy.ProxyTestKit;

namespace Surl.Protocol.HttpProxy;

[TestClass]
public sealed class NoWritesOnceAbandonedConnectionTests
{
    private static readonly TlsSession Session = new(SslProtocols.Tls12, TlsCipherSuite.TLS_ECDHE_RSA_WITH_AES_256_GCM_SHA384, "h2", null, null);

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public async Task EveryMember_BeforeAbandonment_GoesToTheConnection()
    {
        var local = new IPEndPoint(IPAddress.Loopback, 3129);
        var inner = new InMemoryConnection([Bytes("in")], local, initialTlsSession: Session);
        var connection = new NoWritesOnceAbandonedConnection(inner, CancellationToken.None);
        var buffer = new byte[4];

        var read = await connection.ReadAsync(buffer, TestContext.CancellationToken);
        await connection.WriteAsync("x"u8.ToArray(), TestContext.CancellationToken);
        await connection.CompleteWritesAsync(TestContext.CancellationToken);
        await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => connection.UpgradeToTlsAsync(TestContext.CancellationToken).AsTask());
        connection.Abort();
        await connection.DisposeAsync();

        Assert.AreEqual("in", Latin1(buffer[..read]));
        Assert.AreEqual(local, connection.LocalEndPoint);
        Assert.AreEqual(inner.RemoteEndPoint, connection.RemoteEndPoint);
        Assert.AreSame(Session, connection.TlsSession);
        Assert.AreEqual("x", Latin1(inner.WrittenBytes));
        Assert.IsTrue(inner.WritesCompleted);
        Assert.IsTrue(inner.Aborted);
        Assert.IsTrue(inner.Disposed);
    }

    [TestMethod]
    public void WriteAsyncAndCompleteWritesAsync_Abandoned_ThrowAndReachNothing()
    {
        var inner = new InMemoryConnection([]);
        var connection = new NoWritesOnceAbandonedConnection(inner, new CancellationToken(canceled: true));

        Assert.ThrowsExactly<OperationCanceledException>(() => { _ = connection.WriteAsync("x"u8.ToArray(), TestContext.CancellationToken); });
        Assert.ThrowsExactly<OperationCanceledException>(() => { _ = connection.CompleteWritesAsync(TestContext.CancellationToken); });

        Assert.IsEmpty(inner.WrittenBytes);
        Assert.IsFalse(inner.WritesCompleted);
    }
}
