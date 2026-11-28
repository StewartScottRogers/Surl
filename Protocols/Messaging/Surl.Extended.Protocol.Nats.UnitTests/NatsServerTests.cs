using System.Net;
using System.Text;
using Surl.Protocol.Abstractions;

namespace Surl.Extended.Protocol.Nats.UnitTests;

[TestClass]
public sealed class NatsServerTests
{
    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public void Constructor_NullPolicy_Throws()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => new NatsServer(null!, UnitTestMessageBus.Create()));
    }

    [TestMethod]
    public void Constructor_NullBus_Throws()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => new NatsServer(new UnitTestNatsAuthenticationPolicy(), null!));
    }

    [TestMethod]
    public async Task ServeAsync_BusBoundBelowMaxMessage_IsTheInfoMaxPayload()
    {
        var server = new NatsServer(new UnitTestNatsAuthenticationPolicy(), new Surl.MessageBus.MessageBus(TimeProvider.System, maxMessageBytes: 1000));
        var connection = new InMemoryConnection([], new IPEndPoint(IPAddress.Loopback, 4222));

        await server.ServeAsync(connection, Context());

        Assert.Contains("\"max_payload\":1000,", Encoding.UTF8.GetString(connection.WrittenBytes));
    }

    [TestMethod]
    [DataRow(104857600L, 104857600L)]
    [DataRow(long.MaxValue, 2147418055L)]
    public async Task ServeAsync_NoMaxMessage_InfoMaxPayloadIsTheBusBoundCappedAtOneArrayLessTheLineReserve(long busBound, long maxPayload)
    {
        var server = new NatsServer(new UnitTestNatsAuthenticationPolicy(), new Surl.MessageBus.MessageBus(TimeProvider.System, maxMessageBytes: busBound));
        var connection = new InMemoryConnection([], new IPEndPoint(IPAddress.Loopback, 4222));
        var context = Context() with { Limits = ExchangeLimits.Default with { MaxMessageBytes = 0 } };

        await server.ServeAsync(connection, context);

        Assert.Contains($"\"max_payload\":{maxPayload},", Encoding.UTF8.GetString(connection.WrittenBytes));
    }

    [TestMethod]
    public void Schemes_Default_AreNatsAndNatss()
    {
        CollectionAssert.AreEqual(new[] { "nats", "natss" }, new NatsServer(new UnitTestNatsAuthenticationPolicy(), UnitTestMessageBus.Create()).Schemes.ToArray());
    }

    [TestMethod]
    public void ServerId_TwoServers_AreEach22UpperCaseLettersAndDigitsAndDiffer()
    {
        var first = new NatsServer(new UnitTestNatsAuthenticationPolicy(), UnitTestMessageBus.Create()).ServerId;
        var second = new NatsServer(new UnitTestNatsAuthenticationPolicy(), UnitTestMessageBus.Create()).ServerId;

        Assert.MatchesRegex("^[A-Z0-9]{22}$", first);
        Assert.MatchesRegex("^[A-Z0-9]{22}$", second);
        Assert.AreNotEqual(first, second);
    }

    private static string SeededServerId(int seed) =>
        new NatsServer(
            new UnitTestNatsAuthenticationPolicy(),
            UnitTestMessageBus.Create(),
            null,
            new UnitTestSeededIdentifierRandom(seed)).ServerId;

    [TestMethod]
    public void ServerId_SameSeededSource_IsTheSameEveryRun()
    {
        var first = SeededServerId(7);
        var second = SeededServerId(7);

        Assert.AreEqual(first, second);
        Assert.MatchesRegex("^[A-Z0-9]{22}$", first);
    }

    [TestMethod]
    public void ServerId_DifferentSeeds_Differ()
    {
        Assert.AreNotEqual(SeededServerId(1), SeededServerId(2));
    }

    [TestMethod]
    public void ServerId_SourceGivingEachByteBelowTheLimit_DrawsEveryAlphabetCharacter()
    {
        var seen = new HashSet<char>();
        for (var start = 0; start < 252; start += 22)
        {
            var bytes = Enumerable.Range(start, 22).Select(value => (byte)(value % 252)).ToArray();
            seen.UnionWith(NatsServer.DrawServerId(new UnitTestByteSequenceIdentifierRandom(bytes)));
        }

        Assert.HasCount(36, seen);
    }

    [TestMethod]
    public void ServerId_ByteOfEachValue_MapsToItsRemainderModuloTheAlphabet()
    {
        const string Alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789";

        for (var value = 0; value < 252; value++)
        {
            var id = NatsServer.DrawServerId(new UnitTestByteSequenceIdentifierRandom([(byte)value]));

            Assert.AreEqual(new string(Alphabet[value % 36], 22), id);
        }
    }

    [TestMethod]
    public void ServerId_BytesAtOrAboveTheLimit_AreDrawnAgain()
    {
        var source = new UnitTestByteSequenceIdentifierRandom([252, 255, 1]);

        var id = NatsServer.DrawServerId(source);

        Assert.AreEqual(new string('B', 22), id);
    }

    [TestMethod]
    public async Task ServeAsync_NullArguments_Throw()
    {
        var server = new NatsServer(new UnitTestNatsAuthenticationPolicy(), UnitTestMessageBus.Create());

        await Assert.ThrowsExactlyAsync<ArgumentNullException>(() => server.ServeAsync(null!, Context()));
        await Assert.ThrowsExactlyAsync<ArgumentNullException>(() => server.ServeAsync(new InMemoryConnection([]), null!));
    }

    [TestMethod]
    public async Task ServeAsync_TwoConnections_SendInfoFirstWithClientIdsInAcceptOrder()
    {
        var server = new NatsServer(new UnitTestNatsAuthenticationPolicy(), UnitTestMessageBus.Create());
        var first = new InMemoryConnection([], new IPEndPoint(IPAddress.Loopback, 4222));
        var second = new InMemoryConnection([], new IPEndPoint(IPAddress.Loopback, 4222));

        await server.ServeAsync(first, Context());
        await server.ServeAsync(second, Context());

        Assert.AreEqual(Info(server.ServerId, 1, authRequired: true), Encoding.UTF8.GetString(first.WrittenBytes));
        Assert.AreEqual(Info(server.ServerId, 2, authRequired: true), Encoding.UTF8.GetString(second.WrittenBytes));
    }

    [TestMethod]
    public async Task ServeAsync_AllowsAnonymous_InfoSaysNoAuthRequired()
    {
        var server = new NatsServer(new UnitTestNatsAuthenticationPolicy(), UnitTestMessageBus.Create(), new NatsServerOptions { AllowsAnonymous = true });
        var connection = new InMemoryConnection([], new IPEndPoint(IPAddress.Loopback, 4222));

        await server.ServeAsync(connection, Context());

        Assert.AreEqual(Info(server.ServerId, 1, authRequired: false), Encoding.UTF8.GetString(connection.WrittenBytes));
    }

    [TestMethod]
    [DataRow(ConnectionRefusal.TooManyConnections)]
    [DataRow(ConnectionRefusal.TooManyConnectionsFromAddress)]
    public async Task WriteRefusalAsync_EitherLimit_IsMaximumConnectionsExceededWithNoInfoThenClosed(ConnectionRefusal refusal)
    {
        var connection = new InMemoryConnection([]);

        await new NatsServer(new UnitTestNatsAuthenticationPolicy(), UnitTestMessageBus.Create()).WriteRefusalAsync(connection, refusal, TestContext.CancellationToken);

        Assert.AreEqual("-ERR 'Maximum Connections Exceeded'\r\n", Encoding.UTF8.GetString(connection.WrittenBytes));
        Assert.IsTrue(connection.WritesCompleted);
    }

    [TestMethod]
    public async Task WriteRefusalAsync_NullConnection_Throws()
    {
        var server = new NatsServer(new UnitTestNatsAuthenticationPolicy(), UnitTestMessageBus.Create());

        await Assert.ThrowsExactlyAsync<ArgumentNullException>(
            () => server.WriteRefusalAsync(null!, ConnectionRefusal.TooManyConnections, TestContext.CancellationToken).AsTask());
    }

    // ADR-0113 decision 1, written by hand from its table.
    internal static string Info(string serverId, int clientId, bool authRequired) =>
        $"INFO {{\"server_id\":\"{serverId}\",\"server_name\":\"{serverId}\",\"version\":\"2.10.0\",\"proto\":1,"
        + $"\"host\":\"127.0.0.1\",\"port\":4222,\"headers\":true,\"max_payload\":1048576,\"client_id\":{clientId},"
        + $"\"client_ip\":\"127.0.0.1\",\"auth_required\":{(authRequired ? "true" : "false")},"
        + "\"tls_required\":false,\"tls_verify\":false,\"tls_available\":false}\r\n";

    private ExchangeContext Context() => new(
        1,
        new ListenUrl("nats", "127.0.0.1", 4222).WithBoundPort(4222),
        new IPEndPoint(IPAddress.Loopback, 4222),
        new IPEndPoint(IPAddress.Loopback, 50000),
        new RecordingExchangeLog(),
        new ManualTimeProvider(),
        TestContext.CancellationToken);
}
