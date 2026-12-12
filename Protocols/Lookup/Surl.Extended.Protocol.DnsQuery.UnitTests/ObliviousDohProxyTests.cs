using System.Text;
using Surl.Protocol.Abstractions;

namespace Surl.Extended.Protocol.DnsQuery;

/// <summary>The Oblivious DoH proxy's relay (RFC 9230 sections 4.1, 4.3 and 4.5; ADR-0222 decision 4), over the in-memory TLS seam.</summary>
[TestClass]
public sealed class ObliviousDohProxyTests
{
    private static readonly ObliviousDohProxyTarget Target = new("target.test", 443, "/dns-query");

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public async Task RelayAsync_ATargetThatAnswers_SendsOnlyTheAllowedFieldsAndReturnsTheAnswerUnchanged()
    {
        var connection = new InMemoryConnection([Encoding.ASCII.GetBytes("HTTP/1.1 200 OK\r\nContent-Type: application/oblivious-dns-message\r\nContent-Length: 4\r\n\r\n\x01\x02\x03\x04")]);
        var connector = new InMemoryOriginTlsConnector().ScriptConnection("target.test", 443, connection);

        var result = await new ObliviousDohProxy(connector, TimeProvider.System).RelayAsync(Target, [9, 8, 7], TestContext.CancellationToken);

        byte[] expected = [.. Encoding.ASCII.GetBytes("POST /dns-query HTTP/1.1\r\nHost: target.test\r\nContent-Type: application/oblivious-dns-message\r\nAccept: application/oblivious-dns-message\r\nContent-Length: 3\r\nConnection: close\r\n\r\n"), 9, 8, 7];
        CollectionAssert.AreEqual(expected, connection.WrittenBytes);
        Assert.AreEqual(200, result.Status.Code);
        Assert.AreEqual("application/oblivious-dns-message", result.ContentType);
        CollectionAssert.AreEqual(new byte[] { 1, 2, 3, 4 }, result.Body);
        Assert.AreEqual("surl; received-status=200", result.ProxyStatus);
        Assert.IsTrue(connection.Disposed);
    }

    [TestMethod]
    public async Task RelayAsync_ANonDefaultPort_NamesItInTheHostFieldAndConnectsToIt()
    {
        var connection = new InMemoryConnection([Encoding.ASCII.GetBytes("HTTP/1.1 200 OK\r\nContent-Length: 0\r\n\r\n")]);
        var connector = new InMemoryOriginTlsConnector().ScriptConnection("::1", 8443, connection);

        await new ObliviousDohProxy(connector, TimeProvider.System).RelayAsync(new ObliviousDohProxyTarget("::1", 8443, "/x"), [1], TestContext.CancellationToken);

        StringAssert.Contains(Encoding.ASCII.GetString(connection.WrittenBytes), "\r\nHost: [::1]:8443\r\n");
        Assert.AreEqual(new OriginTlsConnectionRequest("::1", 8443, "::1", true, ObliviousDohProxy.DefaultTimeout), connector.Requests.Single());
    }

    [TestMethod]
    public async Task RelayAsync_ByDefault_AsksTheConnectorToVerifyTheCertificateForTheTargetsName()
    {
        var connector = new InMemoryOriginTlsConnector().ScriptConnection("target.test", 443, new InMemoryConnection([Encoding.ASCII.GetBytes("HTTP/1.1 200 OK\r\nContent-Length: 0\r\n\r\n")]));

        await new ObliviousDohProxy(connector, TimeProvider.System).RelayAsync(Target, [1], TestContext.CancellationToken);

        Assert.IsTrue(connector.Requests.Single().VerifyCertificate);
        Assert.AreEqual("target.test", connector.Requests.Single().ServerName);
    }

    [TestMethod]
    public async Task RelayAsync_WhenTrustingAnyCertificate_AsksTheConnectorNotToVerifyIt()
    {
        var connector = new InMemoryOriginTlsConnector().ScriptConnection("target.test", 443, new InMemoryConnection([Encoding.ASCII.GetBytes("HTTP/1.1 200 OK\r\nContent-Length: 0\r\n\r\n")]));

        await new ObliviousDohProxy(connector, TimeProvider.System, trustAnyCertificate: true, timeout: TimeSpan.FromSeconds(5)).RelayAsync(Target, [1], TestContext.CancellationToken);

        Assert.IsFalse(connector.Requests.Single().VerifyCertificate);
        Assert.AreEqual(TimeSpan.FromSeconds(5), connector.Requests.Single().Timeout);
    }

    [TestMethod]
    [DataRow(OriginConnectionFailure.NotAllowed, 403, "http_request_denied", "forbidden")]
    [DataRow(OriginConnectionFailure.HostNotFound, 502, "destination_not_found", "bad gateway")]
    [DataRow(OriginConnectionFailure.Refused, 502, "connection_refused", "bad gateway")]
    [DataRow(OriginConnectionFailure.Unreachable, 502, "destination_ip_unroutable", "bad gateway")]
    [DataRow(OriginConnectionFailure.TlsHandshakeFailed, 502, "tls_protocol_error", "bad gateway")]
    [DataRow(OriginConnectionFailure.TimedOut, 504, "connection_timeout", "gateway timeout")]
    [DataRow((OriginConnectionFailure)99, 502, "connection_refused", "bad gateway")]
    public async Task RelayAsync_ATargetThatCannotBeConnectedTo_IsAFixedRefusalNamingNoAddress(OriginConnectionFailure failure, int status, string error, string text)
    {
        var connector = new InMemoryOriginTlsConnector().ScriptFailure("target.test", 443, failure);

        var result = await new ObliviousDohProxy(connector, TimeProvider.System).RelayAsync(Target, [1], TestContext.CancellationToken);

        Assert.AreEqual(status, result.Status.Code);
        Assert.AreEqual("surl; error=" + error, result.ProxyStatus);
        Assert.AreEqual(text, Encoding.ASCII.GetString(result.Body));
        Assert.AreEqual("text/plain", result.ContentType);
    }

    [TestMethod]
    public async Task RelayAsync_ATargetThatAnswersNothingReadable_Is502HttpResponseIncomplete()
    {
        var connector = new InMemoryOriginTlsConnector().ScriptConnection("target.test", 443, new InMemoryConnection([Encoding.ASCII.GetBytes("HTTP/1.1 200 OK\r\nContent-Length: 9\r\n\r\nabc")]));

        var result = await new ObliviousDohProxy(connector, TimeProvider.System).RelayAsync(Target, [1], TestContext.CancellationToken);

        Assert.AreEqual(502, result.Status.Code);
        Assert.AreEqual("surl; error=http_response_incomplete", result.ProxyStatus);
    }

    [TestMethod]
    public async Task RelayAsync_AnAnswerReadAcrossSeveralReads_IsReassembled()
    {
        var connector = new InMemoryOriginTlsConnector().ScriptConnection("target.test", 443, new InMemoryConnection([Encoding.ASCII.GetBytes("HTTP/1.1 200 OK\r\nContent-"), Encoding.ASCII.GetBytes("Length: 2\r\n\r\nh"), Encoding.ASCII.GetBytes("i")]));

        var result = await new ObliviousDohProxy(connector, TimeProvider.System).RelayAsync(Target, [1], TestContext.CancellationToken);

        Assert.AreEqual("hi", Encoding.ASCII.GetString(result.Body));
    }

    [TestMethod]
    public async Task RelayAsync_AConnectionTheTargetResets_Is502HttpResponseIncomplete()
    {
        var connector = new InMemoryOriginTlsConnector().ScriptConnection("target.test", 443, new DnsResetOnReadConnection());

        var result = await new ObliviousDohProxy(connector, TimeProvider.System).RelayAsync(Target, [1], TestContext.CancellationToken);

        Assert.AreEqual(502, result.Status.Code);
        Assert.AreEqual("surl; error=http_response_incomplete", result.ProxyStatus);
    }

    [TestMethod]
    public async Task RelayAsync_ATargetThatNeverAnswers_Is504OnceTheTimeoutPassesOnTheInjectedClock()
    {
        var clock = new ManualTimeProvider();
        var connection = new InMemoryConnection([], peerHalfClosesWhenExhausted: false);
        var connector = new InMemoryOriginTlsConnector().ScriptConnection("target.test", 443, connection);

        var relay = new ObliviousDohProxy(connector, clock).RelayAsync(Target, [1], TestContext.CancellationToken);
        Assert.IsFalse(relay.IsCompleted);
        clock.Advance(ObliviousDohProxy.DefaultTimeout + TimeSpan.FromSeconds(1));
        var result = await relay;

        Assert.AreEqual(504, result.Status.Code);
        Assert.AreEqual("surl; error=connection_timeout", result.ProxyStatus);
    }

    [TestMethod]
    public async Task RelayAsync_WhenTheClientCancels_Cancels()
    {
        var connection = new InMemoryConnection([], peerHalfClosesWhenExhausted: false);
        var connector = new InMemoryOriginTlsConnector().ScriptConnection("target.test", 443, connection);
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();

        await Assert.ThrowsExactlyAsync<OperationCanceledException>(async () =>
            await new ObliviousDohProxy(connector, new ManualTimeProvider()).RelayAsync(Target, [1], cancellation.Token));
    }

    [TestMethod]
    public void Constructor_ANullConnectorOrClock_Throws()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => new ObliviousDohProxy(null!, TimeProvider.System));
        Assert.ThrowsExactly<ArgumentNullException>(() => new ObliviousDohProxy(new InMemoryOriginTlsConnector(), null!));
    }

    [TestMethod]
    public async Task RelayAsync_ANullTargetOrBody_Throws()
    {
        var proxy = new ObliviousDohProxy(new InMemoryOriginTlsConnector(), TimeProvider.System);

        await Assert.ThrowsExactlyAsync<ArgumentNullException>(async () => await proxy.RelayAsync(null!, [1], TestContext.CancellationToken));
        await Assert.ThrowsExactlyAsync<ArgumentNullException>(async () => await proxy.RelayAsync(Target, null!, TestContext.CancellationToken));
    }
}
