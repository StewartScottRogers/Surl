using System.Net;
using Surl.HttpMessage;
using Surl.Protocol.Abstractions;

namespace Surl.Extended.Protocol.Grpc;

/// <summary>
/// <see cref="Http1GrpcExchangeStream"/>'s answers about itself that a served call never asks: what a note
/// calls it, and that the server never ends an HTTP/1.1 connection on a call's behalf.
/// </summary>
[TestClass]
public sealed class Http1GrpcExchangeStreamTests
{
    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public void Properties_ARequestOnAConnection_NameItAndAreNotEndedByTheServer()
    {
        var context = new ExchangeContext(
            1,
            new ListenUrl("grpc", "127.0.0.1", 80).WithBoundPort(80),
            new IPEndPoint(IPAddress.Loopback, 80),
            new IPEndPoint(IPAddress.Loopback, 50000),
            new RecordingExchangeLog(),
            new ShortTimersOnlyTimeProvider(),
            TestContext.CancellationToken);
        var head = new HttpRequestHead("POST", "/surl.test.Echo/Echo", new Version(1, 1), [new HttpRequestField("Host", "x")]);

        var stream = new Http1GrpcExchangeStream(new InMemoryConnection([]), context, head, [], isBodyPastTheLimit: false);

        Assert.AreEqual("The HTTP/1.1 request", stream.Name);
        Assert.IsFalse(stream.IsConnectionEndedByServer);
        Assert.IsFalse(stream.HasRequestBodyEndedEarly);
        Assert.IsFalse(stream.IsClosingAfterResponse);
        Assert.AreEqual("host", stream.Fields.Single().Key);
    }
}
