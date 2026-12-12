using System.Text;

namespace Surl.Protocol.Abstractions;

/// <summary>
/// <see cref="InMemoryOriginTlsConnector"/>, the <see cref="IOriginTlsConnector"/> server tests use
/// (ADR-0222, decision 4).
/// </summary>
[TestClass]
public sealed class InMemoryOriginTlsConnectorTests
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(30);

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public async Task ConnectAsync_ScriptedOrigin_HandsOutItsConnectionAndRecordsTheRequest()
    {
        var origin = new InMemoryConnection([Encoding.ASCII.GetBytes("HTTP/1.1 200 OK\r\n\r\n")]);
        IOriginTlsConnector connector = new InMemoryOriginTlsConnector().ScriptConnection("origin.example", 443, origin);

        var connection = await connector.ConnectAsync("origin.example", 443, "name.example", true, Timeout, TestContext.CancellationToken);

        Assert.AreSame(origin, connection);
        CollectionAssert.AreEqual(
            new[] { new OriginTlsConnectionRequest("origin.example", 443, "name.example", true, Timeout) },
            ((InMemoryOriginTlsConnector)connector).Requests.ToArray());
    }

    [TestMethod]
    public async Task ConnectAsync_HostDiffersOnlyInCase_IsTheSameOrigin()
    {
        var origin = new InMemoryConnection([]);
        var connector = new InMemoryOriginTlsConnector().ScriptConnection("Origin.Example", 443, origin);

        var connection = await connector.ConnectAsync("origin.example", 443, "origin.example", false, Timeout, TestContext.CancellationToken);

        Assert.AreSame(origin, connection);
        Assert.IsFalse(connector.Requests[0].VerifyCertificate);
    }

    [TestMethod]
    public async Task ConnectAsync_ScriptsOfOneOrigin_AreTakenInOrderThenRefused()
    {
        var origin = new InMemoryConnection([]);
        var connector = new InMemoryOriginTlsConnector()
            .ScriptFailure("localhost", 443, OriginConnectionFailure.TlsHandshakeFailed)
            .ScriptConnection("localhost", 443, origin);

        var first = await Assert.ThrowsExactlyAsync<OriginConnectionException>(
            () => connector.ConnectAsync("localhost", 443, "localhost", true, Timeout, TestContext.CancellationToken).AsTask());
        var second = await connector.ConnectAsync("localhost", 443, "localhost", true, Timeout, TestContext.CancellationToken);
        var third = await Assert.ThrowsExactlyAsync<OriginConnectionException>(
            () => connector.ConnectAsync("localhost", 443, "localhost", true, Timeout, TestContext.CancellationToken).AsTask());

        Assert.AreEqual(OriginConnectionFailure.TlsHandshakeFailed, first.Failure);
        StringAssert.Contains(first.Message, "localhost:443");
        Assert.AreSame(origin, second);
        Assert.AreEqual(OriginConnectionFailure.Refused, third.Failure);
        Assert.HasCount(3, connector.Requests);
    }

    [TestMethod]
    public async Task ConnectAsync_UnscriptedPort_ThrowsRefused()
    {
        var connector = new InMemoryOriginTlsConnector().ScriptConnection("localhost", 443, new InMemoryConnection([]));

        var exception = await Assert.ThrowsExactlyAsync<OriginConnectionException>(
            () => connector.ConnectAsync("localhost", 444, "localhost", true, Timeout, TestContext.CancellationToken).AsTask());

        Assert.AreEqual(OriginConnectionFailure.Refused, exception.Failure);
    }

    [TestMethod]
    public async Task ConnectAsync_Cancelled_ThrowsWithoutRecording()
    {
        var connector = new InMemoryOriginTlsConnector();

        await Assert.ThrowsAsync<OperationCanceledException>(
            () => connector.ConnectAsync("localhost", 443, "localhost", true, Timeout, new CancellationToken(canceled: true)).AsTask());

        Assert.IsEmpty(connector.Requests);
    }

    [TestMethod]
    public void Script_EmptyHostOrNullConnection_Throws()
    {
        var connector = new InMemoryOriginTlsConnector();

        Assert.ThrowsExactly<ArgumentException>(() => connector.ScriptFailure("", 443, OriginConnectionFailure.Refused));
        Assert.ThrowsExactly<ArgumentNullException>(() => connector.ScriptConnection("localhost", 443, null!));
    }

    [TestMethod]
    public async Task ConnectAsync_EmptyHostOrServerName_Throws()
    {
        var connector = new InMemoryOriginTlsConnector();

        await Assert.ThrowsExactlyAsync<ArgumentException>(
            () => connector.ConnectAsync("", 443, "name", true, Timeout, TestContext.CancellationToken).AsTask());
        await Assert.ThrowsExactlyAsync<ArgumentException>(
            () => connector.ConnectAsync("host", 443, "", true, Timeout, TestContext.CancellationToken).AsTask());
    }
}
